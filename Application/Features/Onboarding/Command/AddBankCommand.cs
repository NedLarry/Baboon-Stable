using Domain.Dtos;
using Domain.Persistence;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using MediatR;

public class AddBankCommand : IRequest<BaseResponse>
{
    public string BankCode { get; set; }
    public string? BankName { get; set; }
    public string AccountNumber { get; set; }
}

public class AddBankCommandHandler : IRequestHandler<AddBankCommand, BaseResponse>
{
    private readonly ApplicationDbContext _context;

    public AddBankCommandHandler(ApplicationDbContext _context)
    {
        this._context = _context;
    }

    public async Task<BaseResponse> Handle(AddBankCommand request, CancellationToken cancellationToken)
    {
        var bank = new Bank
        {
            BankCode = request.BankCode,
            BankName = request.BankName,
            AccountNumber = request.AccountNumber,
            UserId = "user-id" // Replace with actual user ID retrieval logic
        };

        await _context.Banks.AddAsync(bank);
        await _context.SaveChangesAsync();

        return new BaseResponse
        {
            success = true,
            message = "Bank added successfully."
        };
    }
}