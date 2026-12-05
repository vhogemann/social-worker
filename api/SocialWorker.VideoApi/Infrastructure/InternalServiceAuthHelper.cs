using System.Security.Cryptography;
using System.Text;

namespace SocialWorker.VideoApi.Infrastructure;

public static class InternalServiceAuthHelper
{
    public const string HeaderName = "X-VideoStudio-Internal-Key";

    public static bool IsAuthorizedInternalCall(HttpContext httpContext, VideoStudioOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.InternalServiceKey))
        {
            if (httpContext.Request.Headers.TryGetValue(HeaderName, out var providedValues))
            {
                var provided = providedValues.ToString();
                var expectedBytes = Encoding.UTF8.GetBytes(options.InternalServiceKey);
                var providedBytes = Encoding.UTF8.GetBytes(provided);
                if (expectedBytes.Length == providedBytes.Length
                    && CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes))
                {
                    return true;
                }
            }
        }

        return httpContext.User.Identity?.IsAuthenticated == true;
    }
}

public static class VideoStoragePathHelper
{
    public static string ResolveSafePath(string rootPath, string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        var fullRoot = Path.GetFullPath(rootPath);
        var normalizedRelative = relativePath.Replace('\\', '/').TrimStart('/');
        var candidate = Path.GetFullPath(Path.Combine(fullRoot, normalizedRelative));

        var rootWithSeparator = fullRoot.EndsWith(Path.DirectorySeparatorChar)
            ? fullRoot
            : fullRoot + Path.DirectorySeparatorChar;

        if (!candidate.StartsWith(rootWithSeparator, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Path '{relativePath}' escapes configured root.");
        }

        return candidate;
    }
}
