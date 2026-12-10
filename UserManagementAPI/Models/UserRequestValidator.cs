using System.Net.Mail;

namespace UserManagementAPI.Models;

/// <summary>
/// Lightweight validation for user payloads, without pulling extra packages.
/// Accepts nullable inputs on purpose: a JSON body can legally contain
/// <c>null</c> for any field, so validation (not the repository) is the place
/// that turns bad input into a clean 400 instead of a NullReferenceException.
/// Returns a dictionary keyed by field name, ready for Results.ValidationProblem.
/// </summary>
public static class UserRequestValidator
{
    public const int MaxNameLength = 100;
    public const int MaxEmailLength = 254;
    public const int MaxDepartmentLength = 100;

    public static Dictionary<string, string[]> Validate(
        string? firstName,
        string? lastName,
        string? email,
        string? department)
    {
        var errors = new Dictionary<string, string[]>();

        ValidateRequiredText(errors, "firstName", "First name", firstName, MaxNameLength);
        ValidateRequiredText(errors, "lastName", "Last name", lastName, MaxNameLength);
        ValidateEmail(errors, email);

        // Department is optional, but still bounded so it cannot bloat the store.
        if (department is not null && department.Length > MaxDepartmentLength)
        {
            errors["department"] = [$"Department must be at most {MaxDepartmentLength} characters."];
        }

        return errors;
    }

    private static void ValidateRequiredText(
        Dictionary<string, string[]> errors,
        string field,
        string label,
        string? value,
        int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors[field] = [$"{label} is required."];
            return;
        }

        if (value.Trim().Length > maxLength)
        {
            errors[field] = [$"{label} must be at most {maxLength} characters."];
        }
    }

    private static void ValidateEmail(Dictionary<string, string[]> errors, string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            errors["email"] = ["Email is required."];
            return;
        }

        var trimmed = email.Trim();

        if (trimmed.Length > MaxEmailLength)
        {
            errors["email"] = [$"Email must be at most {MaxEmailLength} characters."];
            return;
        }

        if (!IsValidEmail(trimmed))
        {
            errors["email"] = ["Email format is invalid."];
        }
    }

    private static bool IsValidEmail(string email)
    {
        try
        {
            var parsed = new MailAddress(email);

            // MailAddress happily accepts "user@host" without a real domain; require
            // a dot in the host so obvious typos ("a@b") are rejected.
            return string.Equals(parsed.Address, email, StringComparison.OrdinalIgnoreCase)
                   && parsed.Host.Contains('.');
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
