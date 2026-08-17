using Serilog;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Encodings.Web;

namespace Application.Emails
{
    public interface IEmailTemplateRenderer
    {
        /// <summary>
        /// Loads a template and substitutes <c>{{Placeholder}}</c> tokens with the values given.
        /// </summary>
        /// <param name="templateName">File name under Templates/, e.g. "EmailVerification.html".</param>
        /// <param name="values">
        /// Placeholder values. Every one is HTML-encoded on the way in, except keys listed in
        /// <see cref="RawValueKeys"/> - those are URLs this application built itself.
        /// </param>
        string Render(string templateName, IDictionary<string, string?> values);
    }

    /// <summary>
    /// Renders the email bodies from templates embedded in this assembly.
    /// </summary>
    /// <remarks>
    /// Embedded rather than loose files on disk: the templates then travel with the DLL, so
    /// there is no content-root-relative path to get wrong between running from the IDE, from
    /// <c>dotnet run</c>, and from a published container.
    /// </remarks>
    public class EmailTemplateRenderer : IEmailTemplateRenderer
    {
        /// <summary>
        /// Placeholders substituted verbatim. Confined to links this application constructs -
        /// HTML-encoding a URL would break the <c>&amp;</c> between its query parameters.
        /// </summary>
        private static readonly HashSet<string> RawValueKeys = new(StringComparer.Ordinal)
        {
            "ActionUrl",
            "SignInUrl",
            "SupportUrl",

            // Markup this application chooses from a fixed set, never anything a caller supplies.
            "Glyph",
        };

        private static readonly ConcurrentDictionary<string, string> Cache = new(StringComparer.Ordinal);

        private const string ResourceNamespace = "Application.Emails.Templates";

        public string Render(string templateName, IDictionary<string, string?> values)
        {
            var template = Cache.GetOrAdd(templateName, Load);

            var rendered = template;

            foreach (var (key, value) in values)
            {
                // A user's own first name reaches these templates. Encoding it is what stops a
                // display name of "<script>" arriving as markup in someone's inbox.
                var replacement = RawValueKeys.Contains(key)
                    ? value ?? string.Empty
                    : HtmlEncoder.Default.Encode(value ?? string.Empty);

                rendered = rendered.Replace($"{{{{{key}}}}}", replacement, StringComparison.Ordinal);
            }

            return rendered;
        }

        private static string Load(string templateName)
        {
            var assembly = Assembly.GetExecutingAssembly();
            var resourceName = $"{ResourceNamespace}.{templateName}";

            using var stream = assembly.GetManifestResourceStream(resourceName);

            if (stream is null)
            {
                var available = string.Join(", ", assembly.GetManifestResourceNames());

                Log.Error("Email template {Template} is not embedded in the assembly. Available: {Available}",
                    resourceName, available);

                throw new InvalidOperationException(
                    $"Email template '{resourceName}' was not found as an embedded resource.");
            }

            using var reader = new StreamReader(stream);

            return reader.ReadToEnd();
        }
    }
}
