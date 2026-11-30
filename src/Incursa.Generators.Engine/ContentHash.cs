namespace Incursa.Generators.Engine;

using System.Security.Cryptography;
using System.Text;

public static class ContentHash
{
    public static string Compute(string value)
    {
        if (value is null) throw new ArgumentNullException(nameof(value));
        using var algorithm = SHA256.Create();
        var bytes = algorithm.ComputeHash(Encoding.UTF8.GetBytes(value));
        var result = new StringBuilder(bytes.Length * 2);
        foreach (var item in bytes)
        {
            result.Append(item.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        }

        return result.ToString();
    }
}
