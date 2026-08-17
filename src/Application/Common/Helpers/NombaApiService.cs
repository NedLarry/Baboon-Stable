
using Microsoft.Extensions.Configuration;
using Domain.Dtos;
using Serilog;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Distributed;
using System.Text.Json;

namespace Application.Common.Helpers;

public interface INombaApiService
{
    Task<NombaCredentialsResponse> GetNombaCredentialsAsync();

    Task<NombaRefreshTokenResponse> RefreshNombaTokenAsync();

    Task<NombaVirtualAccountResponse> CreateNombaVirtualAccountAsync(string accountName);

    Task<NombaBanksLookup> GetNombaBanksAsync();

    Task<NombaBankNameLookupResponse> LookupBankNameByAccountNumberAsync(string accountNumber, string bankCode);

    Task<NombaTransferResponse> TransferFromSubAccount(string destinationAccountNumber, string bankCode, decimal amount, string narration);

    Task ValidateTokenAsync();
}


public class NombaApiService : INombaApiService
{
    private readonly IConfiguration _configuration;
    private readonly IDistributedCache _cache;

    private const string BANKS_LOOKUP_CACHE_KEY = "nomba_banks_lookup";
    private static readonly TimeSpan TOKEN_CACHE_DURATION = TimeSpan.FromMinutes(50);
    private static readonly TimeSpan BANKS_LOOKUP_CACHE_DURATION = TimeSpan.FromHours(720);

    string accessToken { get; set;} = string.Empty;

    string refreshToken { get; set;} = string.Empty;

    DateTime expiresAt { get; set;}

    public NombaApiService(IConfiguration _configuration, IDistributedCache cache)
    {
        this._configuration = _configuration;
        this._cache = cache;
    }

    public async Task<NombaCredentialsResponse> GetNombaCredentialsAsync()
    {
        try
        {
            var client = new HttpClient();
            var url = $"{_configuration["NombaConnection:BaseUrl"]}auth/token/issue";
            var request = new HttpRequestMessage(HttpMethod.Post, url);

            // Add any necessary headers or content to the request

            request.Headers.Add("accountId", _configuration["NombaConnection:AccountId"]);
            request.Content = 
            new StringContent($"{{\"grant_type\":\"client_credentials\",\"client_id\":\"{_configuration["NombaConnection:ClientId"]}\",\"client_secret\":\"{_configuration["NombaConnection:ClientSecret"]}\"}}", System.Text.Encoding.UTF8, "application/json");
            
            var response = await client.SendAsync(request);
            // Process the response and create the NombaCredentialsResponse object

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                var credentialsResponse = JsonSerializer.Deserialize<NombaCredentialsResponse>(responseContent);
                accessToken = credentialsResponse.data.access_token; // Store the access token for future use
                refreshToken = credentialsResponse.data.refresh_token; // Store the refresh token for future use
                expiresAt = credentialsResponse.data.expiresAt; // Store the expiration time for future use
                return credentialsResponse;
            }

            Log.Error($"Error getting Nomba credentials: {response.StatusCode} - {response.ReasonPhrase}");
            return null;
        }catch (Exception ex)
        {
            Log.Error($"Error getting Nomba credentials: {ex.Message}");
            return null;
        }
    }

    public async Task<NombaVirtualAccountResponse> CreateNombaVirtualAccountAsync(string accountName)
    {
        Log.Information($"Creating Nomba virtual account for: {accountName}");
        try
        {

            await ValidateTokenAsync();

            var requestPayload = new
            {
                accountRef = $"virtual_account_{accountName}_{Guid.NewGuid().ToString().Substring(0, 8)}".Replace("-", ""),
                accountName,
            };

            var client = new HttpClient();
            var url = $"{_configuration["NombaConnection:BaseUrl"]}accounts/virtual";
            var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
            request.Headers.Add("accountId", _configuration["NombaConnection:AccountId"]);
            request.Content = 
            new StringContent(JsonSerializer.Serialize(requestPayload), System.Text.Encoding.UTF8, "application/json");
            
            // Add any necessary headers or content to the request
            var response = await client.SendAsync(request);
            // Process the response and create the NombaCredentialsResponse object

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                var virtualAccountResponse = JsonSerializer.Deserialize<NombaVirtualAccountResponse>(responseContent);
                return virtualAccountResponse;
            }

            Log.Error($"Error creating Nomba virtual account: {response.StatusCode} - {response.ReasonPhrase}");
            return null;
        }
        catch (Exception ex)
        {
            Log.Error($"Error creating Nomba virtual account: {ex.Message}");
            return null;
        }
    }

    public async Task<NombaRefreshTokenResponse> RefreshNombaTokenAsync()
    {
        try
        {

            var client = new HttpClient();
            var url = $"{_configuration["NombaConnection:BaseUrl"]}/auth/token/refresh ";
            var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
            request.Headers.Add("accountId", _configuration["NombaConnection:AccountId"]);
            request.Content = 
            new StringContent($"{{\"grant_type\":\"refresh_token\",\"refresh_token\":\"{refreshToken}\"}}", System.Text.Encoding.UTF8, "application/json");
            
            // Add any necessary headers or content to the request
            var response = await client.SendAsync(request);
            // Process the response and create the NombaCredentialsResponse object

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                var refreshTokenResponse = JsonSerializer.Deserialize<NombaRefreshTokenResponse>(responseContent);
                accessToken = refreshTokenResponse.data.access_token; // Store the new access token for future use
                refreshToken = refreshTokenResponse.data.refresh_token; // Store the new refresh token for future use
                expiresAt = refreshTokenResponse.data.expiresAt; // Store the new expiration time for future use
                return refreshTokenResponse;
            }

            Log.Error($"Error getting Nomba credentials: {response.StatusCode} - {response.ReasonPhrase}");
            return null;
        }
        catch (Exception ex)
        {
            Log.Error($"Error refreshing Nomba token: {ex.Message}");
            return null;
        }
    }

    public async Task<NombaBanksLookup> GetNombaBanksAsync()
    {
        Log.Information("Processing Nomba's banks lookup...");
        try
        {

            // The cache is an optimisation, not a dependency: if Redis is unreachable the
            // lookup still has to reach the API rather than failing the whole request.
            try
            {
                var cachedData = await _cache.GetStringAsync(BANKS_LOOKUP_CACHE_KEY);
                if (!string.IsNullOrEmpty(cachedData))
                {
                    Log.Information("Data retrieved from Redis cache");
                    return JsonSerializer.Deserialize<NombaBanksLookup>(cachedData);
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not read banks lookup from cache, falling back to Nomba's API");
            }

            await ValidateTokenAsync();

            var client = new HttpClient();
            var url = $"{_configuration["NombaConnection:BaseUrl"]}transfers/banks";
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
            request.Headers.Add("accountId", _configuration["NombaConnection:AccountId"]);
            
            // Add any necessary headers or content to the request
            var response = await client.SendAsync(request);
            // Process the response and create the NombaCredentialsResponse object

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                var bankLookupResponse = JsonSerializer.Deserialize<NombaBanksLookup>(responseContent);

                try
                {
                    var options = new DistributedCacheEntryOptions
                    {
                        AbsoluteExpirationRelativeToNow = BANKS_LOOKUP_CACHE_DURATION
                    };
                    await _cache.SetStringAsync(BANKS_LOOKUP_CACHE_KEY, JsonSerializer.Serialize(bankLookupResponse), options);
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Could not cache banks lookup; returning the API result uncached");
                }

                Log.Information("Data retrieved from Nomba's API successfully");

                return bankLookupResponse;
            }

            Log.Error($"Error retrieving Nomba banks lookup: {response.StatusCode} - {response.ReasonPhrase}");
            return null;
        }
        catch (Exception ex)
        {
            Log.Error($"Error retrieving Nomba banks lookup: {ex.Message}");
            return null;
        }
    }

    public async Task<NombaBankNameLookupResponse> LookupBankNameByAccountNumberAsync(string accountNumber, string bankCode)
    {
        Log.Information("Processing Nomba's banks lookup...");
        try
        {

            await ValidateTokenAsync();

            var client = new HttpClient();
            var url = $"{_configuration["NombaConnection:transferUrl"]}transfers/bank/lookup ";
            var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
            request.Headers.Add("accountId", _configuration["NombaConnection:AccountId"]);
            request.Content = 
            new StringContent($"{{\"accountNumber\":\"{accountNumber}\",\"bankCode\":\"{bankCode}\"}}", System.Text.Encoding.UTF8, "application/json");
            
            // Add any necessary headers or content to the request
            var response = await client.SendAsync(request);
            // Process the response and create the NombaCredentialsResponse object

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                var nameLookupResponse = JsonSerializer.Deserialize<NombaBankNameLookupResponse>(responseContent);
                Log.Information("lookup data retrieved from Nomba's API successfully");
                return nameLookupResponse;
            }

            Log.Error($"Error retrieving Nomba banks lookup: {response.StatusCode} - {response.ReasonPhrase}");
            return null;
        }
        catch (Exception ex)
        {
            Log.Error($"Error retrieving name lookup: {ex.Message}");
            return null;
        }
    }

    public async Task<NombaTransferResponse> TransferFromSubAccount(string destinationAccountNumber, string bankCode, decimal amount, string narration)
    {
        try
        {

            await ValidateTokenAsync();

            //perform bankname lookup with account number and bank code.
            var lookupName =await LookupBankNameByAccountNumberAsync(destinationAccountNumber, bankCode);

            var reqeuest = new
            {
                amount,
                accountNumber = destinationAccountNumber,
                narration,
                lookupName.data.accountName,
                senderName = "",
                bankCode,
                merchantTxRef = $"account_disbursement_{Guid.NewGuid().ToString()}",
            };

            var client = new HttpClient();
            var url = $"{_configuration["NombaConnection:transferUrl"]}transfers/bank/{_configuration["NombaConnection:AccountId"]} ";
            var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
            request.Headers.Add("accountId", _configuration["NombaConnection:AccountId"]);
            request.Content = 
            new StringContent(JsonSerializer.Serialize(reqeuest), System.Text.Encoding.UTF8, "application/json");
            
            // Add any necessary headers or content to the request
            var response = await client.SendAsync(request);
            // Process the response and create the NombaCredentialsResponse object

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();

                var transferResponse = JsonSerializer.Deserialize<NombaTransferResponse>(responseContent);

                Log.Information("Data retrieved from Nomba's API successfully");

                return transferResponse;
            }

            Log.Error($"Error performing transfer: {response.StatusCode} - {response.ReasonPhrase}");
            return null;
        }
        catch (Exception ex)
        {
            Log.Error($"Error performing transfer: {ex.Message}");
            return null;
        }
    }

    public async Task ValidateTokenAsync()
    {
        try
        {

            TimeSpan timeUntilExpiration = expiresAt - DateTime.UtcNow;


            if (string.IsNullOrWhiteSpace(accessToken) || DateTime.UtcNow >= expiresAt)
            {
                Log.Information("Access token is missing or expired. Refreshing token...");

                await GetNombaCredentialsAsync();
            }
            else if (timeUntilExpiration >= TOKEN_CACHE_DURATION)
            {
                Log.Information("Access token is about to expire. Refreshing token...");

                await RefreshNombaTokenAsync();
            }

        }
        catch (Exception ex)
        {
            Log.Error($"Error validating token: {ex.Message}");
        }
    }
}