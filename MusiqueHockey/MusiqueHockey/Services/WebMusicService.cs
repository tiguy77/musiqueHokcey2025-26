using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;

namespace MusiqueHockey.Services;

internal sealed record WebAccount(Guid Id, string Email, string DisplayName);
internal sealed record WebLogin(string Token, WebAccount User);
internal sealed record WebTrack(Guid Id, string Title, string Category, string FileName, long SizeBytes, string Sha256);
internal sealed record WebLibrary(WebTrack[] Tracks);
internal sealed record WebSyncItem(string Path, string Title, bool Downloaded);
internal sealed record WebSyncResult(List<WebSyncItem> Items, List<string> Errors);

internal sealed class WebMusicService
{
    internal const string OfficialServer = "https://arena-dj-20.replit.app";
    private const long MaxTrackBytes = 1024L * 1024 * 1024;
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    }) { Timeout = TimeSpan.FromMinutes(5) };

    private readonly Uri origin;
    private readonly string token;

    internal WebMusicService(string server, string token)
    {
        if (!Uri.TryCreate(server.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length != 0 ||
            uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new ArgumentException("Entrez l'adresse HTTPS du site, sans chemin ni paramètres.");
        if (string.IsNullOrWhiteSpace(token) || token.Any(char.IsWhiteSpace))
            throw new ArgumentException("Le jeton de synchronisation est invalide.");
        origin = uri;
        this.token = token;
    }

    internal static async Task<WebLogin> LoginAsync(string email, string password, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(OfficialServer + "/api/desktop/login"));
        request.Content = JsonContent.Create(new { email = email.Trim(), password });
        using var response = await Client.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new UnauthorizedAccessException("Courriel ou mot de passe incorrect.");
        CheckResponse(response);
        var login = await response.Content.ReadFromJsonAsync<WebLogin>(cancellationToken: ct);
        if (login?.User is null || login.User.Id == Guid.Empty ||
            string.IsNullOrWhiteSpace(login.User.Email) || string.IsNullOrWhiteSpace(login.Token) ||
            login.Token.Any(char.IsWhiteSpace))
            throw new InvalidDataException("Réponse de connexion invalide.");
        return login;
    }

    internal async Task LogoutAsync(CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(origin, "/api/desktop/logout"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await Client.SendAsync(request, ct);
        if (response.StatusCode != HttpStatusCode.Unauthorized) CheckResponse(response);
    }

    private HttpRequestMessage Request(string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri(origin, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static void CheckResponse(HttpResponseMessage response)
    {
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new UnauthorizedAccessException("Session expirée ou accès refusé. Reconnectez-vous avec votre compte DJ Arena.");
        response.EnsureSuccessStatusCode();
    }

    internal async Task<WebSyncResult> SyncAsync(string root,
        IProgress<(int current, int total, string title)> progress, CancellationToken cancellation)
    {
        using var request = Request("/api/desktop/library");
        using var response = await Client.SendAsync(request, cancellation);
        CheckResponse(response);
        var library = await response.Content.ReadFromJsonAsync<WebLibrary>(cancellationToken: cancellation)
                      ?? throw new InvalidDataException("Bibliothèque web invalide.");
        if (library.Tracks is null) throw new InvalidDataException("Bibliothèque web invalide.");
        var items = new List<WebSyncItem>();
        var errors = new List<string>();
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < library.Tracks.Length; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var track = library.Tracks[i];
            if (track is null) { errors.Add("Piste invalide."); continue; }
            progress.Report((i + 1, library.Tracks.Length, track.Title ?? "Musique"));
            try
            {
                items.Add(await DownloadAsync(root, track, hashes, cancellation));
            }
            catch (UnauthorizedAccessException error)
            {
                errors.Add(error.Message);
                break;
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                errors.Add($"{track.Title} : délai dépassé; reprise au prochain essai.");
            }
            catch (Exception error) when (error is IOException or InvalidDataException or HttpRequestException or ArgumentException)
            {
                errors.Add($"{track.Title} : {error.Message}");
            }
        }
        return new WebSyncResult(items, errors);
    }

    private async Task<WebSyncItem> DownloadAsync(string root, WebTrack track,
        Dictionary<string, string> hashes, CancellationToken cancellation)
    {
        var hash = track.Sha256?.ToLowerInvariant();
        if (track.Id == Guid.Empty || string.IsNullOrWhiteSpace(track.Title) ||
            !ArenaLibrary.Categories.Any(c => c.Key == track.Category) ||
            !string.Equals(Path.GetExtension(track.FileName), ".mp3", StringComparison.OrdinalIgnoreCase) ||
            track.SizeBytes <= 0 || track.SizeBytes > MaxTrackBytes || hash is null ||
            hash.Length != 64 || !hash.All(Uri.IsHexDigit))
            throw new InvalidDataException("Métadonnées MP3 invalides.");

        var folder = Path.Combine(root, track.Category);
        Directory.CreateDirectory(folder);
        // Stable content-based filenames prevent path traversal, collisions,
        // and downloading the same audio twice into one category.
        var final = Path.Combine(folder, $"web-{hash}.mp3");
        var partial = final + ".part";

        foreach (var existing in Directory.EnumerateFiles(folder, "*.mp3"))
        {
            cancellation.ThrowIfCancellationRequested();
            if (new FileInfo(existing).Length != track.SizeBytes) continue;
            if (!hashes.TryGetValue(existing, out var existingHash))
            {
                existingHash = await HashAsync(existing, cancellation);
                hashes[existing] = existingHash;
            }
            if (existingHash == hash) return new WebSyncItem(existing, track.Title, false);
        }
        if (File.Exists(final))
            throw new IOException("Un fichier local différent occupe déjà cet emplacement; il est conservé.");

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromMinutes(15));
        var ct = deadline.Token;

        long offset = File.Exists(partial) ? new FileInfo(partial).Length : 0;
        if (offset > track.SizeBytes) { File.Delete(partial); offset = 0; }

        if (offset != track.SizeBytes)
        {
            using var request = Request($"/api/desktop/tracks/{track.Id:D}/download");
            if (offset > 0) request.Headers.Range = new RangeHeaderValue(offset, null);
            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            CheckResponse(response);
            if (response.StatusCode == HttpStatusCode.PartialContent)
            {
                var range = response.Content.Headers.ContentRange;
                if (range is null || range.Unit != "bytes" || range.From != offset ||
                    range.To != track.SizeBytes - 1 || range.Length != track.SizeBytes)
                    throw new InvalidDataException("La plage de téléchargement ne correspond pas au fichier.");
            }
            else if (response.StatusCode == HttpStatusCode.OK)
            {
                // A server ignoring Range must send a complete replacement.
                offset = 0;
            }
            else throw new InvalidDataException("Réponse de téléchargement inattendue.");

            if (response.Content.Headers.ContentLength is long length && length != track.SizeBytes - offset)
                throw new InvalidDataException("La taille annoncée ne correspond pas au morceau.");

            await using var input = await response.Content.ReadAsStreamAsync(ct);
            await using var output = new FileStream(partial, offset > 0 ? FileMode.Append : FileMode.Create,
                FileAccess.Write, FileShare.None, 128 * 1024, FileOptions.Asynchronous);
            var buffer = new byte[128 * 1024];
            long total = offset;
            int count;
            while ((count = await input.ReadAsync(buffer.AsMemory(), ct)) != 0)
            {
                if (total + count > track.SizeBytes)
                    throw new InvalidDataException("Le téléchargement dépasse la taille attendue.");
                await output.WriteAsync(buffer.AsMemory(0, count), ct);
                total += count;
            }
            await output.FlushAsync(ct);
            if (total != track.SizeBytes)
                throw new IOException("Téléchargement incomplet; il reprendra au prochain essai.");
        }

        if (await HashAsync(partial, ct) != hash)
        {
            File.Delete(partial);
            throw new InvalidDataException("Le contrôle SHA-256 a échoué. Réessayez.");
        }
        ct.ThrowIfCancellationRequested();
        File.Move(partial, final, overwrite: false);
        hashes[final] = hash;
        return new WebSyncItem(final, track.Title, true);
    }

    private static async Task<string> HashAsync(string path, CancellationToken cancellation)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(file, cancellation)).ToLowerInvariant();
    }
}
