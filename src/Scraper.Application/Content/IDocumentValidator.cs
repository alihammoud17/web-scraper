namespace Scraper.Application.Content;

/// <summary>Checks a candidate's required fields; a valid one comes back as a hashed <see cref="ValidDocument"/>.</summary>
public interface IDocumentValidator
{
    ValidationResult Validate(DocumentCandidate candidate);
}
