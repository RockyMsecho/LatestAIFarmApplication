namespace FarmManagement.API.Common;

/// <summary>One place for the password rules so register, reset, change and create-user all agree.</summary>
public static class PasswordPolicy
{
    private static readonly HashSet<string> CommonPasswords = new(StringComparer.OrdinalIgnoreCase)
    {
        "password","password1","password12","password123","passw0rd","12345678","123456789","1234567890",
        "qwerty123","qwertyuiop","iloveyou1","admin123","admin1234","welcome1","welcome123","letmein123",
        "changeme123","farm1234","farm12345","abc12345","11111111","00000000"
    };

    /// <summary>Returns a plain-English problem, or null when the password is acceptable.</summary>
    public static string? Validate(string? password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
            return "Password must be at least 8 characters.";
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            return "Password must contain at least one letter and one number.";
        if (CommonPasswords.Contains(password))
            return "That password is too common. Please choose a harder one.";
        return null;
    }
}
