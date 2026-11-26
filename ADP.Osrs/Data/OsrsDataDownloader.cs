using System.Net;
using System.Security.Cryptography;

namespace ADP.Osrs.Data;

/// <summary>Downloads the pinned collision map, transports and licence into the data folder when they are missing.</summary>
public static class OsrsDataDownloader
{
    private const int MaxAttempts = 5;

    private static readonly Lazy<HttpClient> SharedHttp = new(CreateHttpClient);

    /// <summary>The one HttpClient used for every download (data files and map tiles).</summary>
    public static HttpClient Http => SharedHttp.Value;

    /// <summary>
    /// Makes sure every data file exists in <c>data/osrs/538fdf3/</c>, downloading what is missing.
    /// In offline mode nothing is downloaded: the files only have to exist.
    /// </summary>
    /// <param name="http">Only for tests; the shared <see cref="Http"/> client is used when null.</param>
    /// <exception cref="FileNotFoundException">Offline mode and a file is missing.</exception>
    /// <exception cref="InvalidDataException">The collision map does not match the pinned SHA-256.</exception>
    public static async Task EnsureAsync(
        string dataDir,
        bool offline = false,
        Action<string>? log = null,
        CancellationToken cancellationToken = default,
        HttpClient? http = null)
    {
        var files = new List<(string Url, string Path, string? Sha256)>
        {
            (OsrsDataSource.CollisionMapUrl, OsrsDataSource.CollisionMapPath(dataDir), OsrsDataSource.CollisionMapSha256),
            (OsrsDataSource.LicenseUrl, OsrsDataSource.LicensePath(dataDir), null),
        };
        foreach (var name in OsrsDataSource.TransportFiles)
        {
            files.Add((OsrsDataSource.TransportUrl(name), OsrsDataSource.TransportPath(dataDir, name), null));
        }

        if (offline)
        {
            var missing = files.Where(file => !File.Exists(file.Path)).Select(file => file.Path).ToList();
            if (missing.Count > 0)
            {
                throw new FileNotFoundException(
                    $"Offline mode, but {missing.Count} data file(s) are missing (first: {missing[0]}). Run once without --offline to download them.",
                    missing[0]);
            }

            return;
        }

        foreach (var (url, path, sha256) in files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (File.Exists(path))
            {
                if (sha256 == null || string.Equals(ComputeSha256(path), sha256, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                log?.Invoke($"{Path.GetFileName(path)} does not match the pinned SHA-256; downloading it again.");
                File.Delete(path);
            }

            log?.Invoke($"Downloading {Path.GetFileName(path)}...");

            var bytes = await GetBytesAsync(http ?? Http, url, cancellationToken).ConfigureAwait(false)
                ?? throw new HttpRequestException($"Not found (404): {url}");

            await WriteAtomicAsync(path, bytes, cancellationToken).ConfigureAwait(false);

            if (sha256 != null)
            {
                string actual = ComputeSha256(path);
                if (!string.Equals(actual, sha256, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(path);
                    throw new InvalidDataException(
                        $"{Path.GetFileName(path)} has SHA-256 {actual}, expected {sha256}. The file was deleted.");
                }
            }
        }
    }

    /// <summary>Lower-case hexadecimal SHA-256 of a file.</summary>
    public static string ComputeSha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    /// <summary>
    /// Downloads a URL. Returns null on 404. Retries 429, 5xx and network errors with exponential backoff.
    /// </summary>
    internal static async Task<byte[]?> GetBytesAsync(HttpClient http, string url, CancellationToken cancellationToken)
    {
        for (int attempt = 1; ; attempt++)
        {
            TimeSpan delay = TimeSpan.FromMilliseconds(500 * (1 << (attempt - 1)) + Random.Shared.Next(250));

            try
            {
                using var response = await http
                    .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);

                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }

                bool retryable = response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;
                if (!retryable || attempt >= MaxAttempts)
                {
                    response.EnsureSuccessStatusCode();
                    return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                }

                if (response.Headers.RetryAfter?.Delta is { } retryAfter && retryAfter > delay)
                {
                    delay = retryAfter < TimeSpan.FromSeconds(60) ? retryAfter : TimeSpan.FromSeconds(60);
                }
            }
            catch (HttpRequestException exception) when (attempt < MaxAttempts && exception.StatusCode == null)
            {
                // Network-level failure (DNS, connection reset, ...): retry.
            }
            catch (IOException) when (attempt < MaxAttempts)
            {
                // The connection dropped while reading the body: retry.
            }
            catch (OperationCanceledException) when (attempt < MaxAttempts && !cancellationToken.IsCancellationRequested)
            {
                // The request timed out (the caller did not cancel): retry.
            }

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Writes to a temporary file next to the target and then moves it into place.</summary>
    internal static async Task WriteAtomicAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temp, bytes, cancellationToken).ConfigureAwait(false);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ADP-Osrs-Pathfinding-Viewer/1.0");
        return client;
    }
}
