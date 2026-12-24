namespace TestCRM.Web.Services;

public static class PhoneVerification
{
    /// <summary>Заглушка вместо SMS. Настоящая отправка и проверка кода встанут на это место.</summary>
    public static bool IsCodeValid(string? code) => code?.Trim() == "0000";

    /// <summary>
    /// Приводит номер к виду +79991234567, чтобы 8 999…, +7 (999)… и 999… были одним человеком.
    /// null, если это не похоже на номер.
    /// </summary>
    public static string? NormalizePhone(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return null;

        var isInternational = input.TrimStart().StartsWith('+');
        var digits = new string(input.Where(char.IsAsciiDigit).ToArray());

        if (isInternational)
            return digits.Length is >= 10 and <= 15 ? "+" + digits : null;

        return digits.Length switch
        {
            10 => "+7" + digits,
            11 when digits[0] is '7' or '8' => "+7" + digits[1..],
            _ => null
        };
    }
}
