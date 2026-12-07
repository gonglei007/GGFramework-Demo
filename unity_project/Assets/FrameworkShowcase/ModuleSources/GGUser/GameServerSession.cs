using System;
using System.Threading;
using System.Threading.Tasks;
using SimpleJson;

namespace GGFramework.GGUser.Auth
{
    public enum GameServerSessionState
    {
        SignedOut,
        SignedIn,
        ReauthenticationRequired
    }

    public readonly struct GameServerHttpResponse
    {
        public GameServerHttpResponse(int statusCode, string body)
        {
            StatusCode = statusCode;
            Body = body ?? "";
        }

        public int StatusCode { get; }
        public string Body { get; }
        public bool IsSuccess => StatusCode >= 200 && StatusCode < 300;
    }

    public interface IGameServerTransport
    {
        Task<GameServerHttpResponse> PostAsync(Uri uri, string json, string bearerToken, CancellationToken cancellationToken);
    }

    /// <summary>Owns one game-server session. Credentials stay in memory for its lifetime.</summary>
    public sealed class GameServerSession : IDisposable
    {
        private sealed class Credentials
        {
            public string UserId;
            public string Access;
            public string Refresh;
        }

        private readonly IGameServerTransport transport;
        private readonly Uri baseUri;
        private readonly Uri loginUri;
        private readonly Uri refreshUri;
        private readonly Uri logoutUri;
        private readonly object gate = new object();
        private readonly SemaphoreSlim serial = new SemaphoreSlim(1);
        private CancellationTokenSource lifetime = new CancellationTokenSource();
        private Credentials credentials;
        private GameServerSessionState state;
        private long revision;
        private bool disposed;

        public GameServerSession(Uri baseUri, IGameServerTransport transport,
            string loginPath = "/ggaccount/token", string refreshPath = "/ggaccount/refresh",
            string logoutPath = "/ggaccount/logout")
        {
            if (baseUri == null || !baseUri.IsAbsoluteUri || !string.IsNullOrEmpty(baseUri.UserInfo) ||
                (baseUri.Scheme != Uri.UriSchemeHttps && !(baseUri.IsLoopback && baseUri.Scheme == Uri.UriSchemeHttp)))
                throw new ArgumentException("Use an HTTPS game server or an HTTP loopback server.", nameof(baseUri));
            this.baseUri = baseUri;
            this.transport = transport ?? throw new ArgumentNullException(nameof(transport));
            loginUri = Resolve(loginPath);
            refreshUri = Resolve(refreshPath);
            logoutUri = Resolve(logoutPath);
        }

        public GameServerSessionState State { get { lock (gate) return state; } }
        public string UserId { get { lock (gate) return credentials?.UserId; } }

        /// <summary>Exchange a successful channel login for a fresh server session.</summary>
        public Task<bool> LoginAsync(LoginResult ticket, CancellationToken cancellationToken = default)
        {
            if (ticket == null) throw new ArgumentNullException(nameof(ticket));
            if (!ticket.success || string.IsNullOrWhiteSpace(ticket.channel) ||
                string.IsNullOrWhiteSpace(ticket.channelUid) || string.IsNullOrWhiteSpace(ticket.channelToken))
                throw new ArgumentException("A successful channel login with a channel, user and ticket is required.", nameof(ticket));
            string payload = new JsonObject
            {
                ["channel"] = ticket.channel,
                ["channelUid"] = ticket.channelUid,
                ["channelToken"] = ticket.channelToken
            }.ToString();

            return RunAsync(async (token, epoch) =>
            {
                lock (gate)
                    if (credentials != null) throw new InvalidOperationException("Log out before starting a different login.");
                Credentials next = ReadCredentials(await Post(loginUri, payload, null, token).ConfigureAwait(false));
                SetCredentials(next, next == null ? GameServerSessionState.ReauthenticationRequired : GameServerSessionState.SignedIn, token, epoch);
                return next != null;
            }, cancellationToken);
        }

        /// <summary>Send a protected POST. A 401 triggers one refresh and at most one retry.</summary>
        public Task<GameServerHttpResponse> PostAuthorizedAsync(string path, string json,
            CancellationToken cancellationToken = default)
        {
            Uri target = Resolve(path);
            if (target == loginUri || target == refreshUri || target == logoutUri)
                throw new ArgumentException("Use the session methods for authentication routes.", nameof(path));
            if (json == null) throw new ArgumentNullException(nameof(json));
            return RunAsync(async (token, epoch) =>
            {
                Credentials current = GetCredentials(token, epoch);
                var response = await Post(target, json, current.Access, token).ConfigureAwait(false);
                if (response.StatusCode != 401) return response;
                Credentials next = await Refresh(current, token, epoch).ConfigureAwait(false);
                if (next == null) return response;
                response = await Post(target, json, next.Access, token).ConfigureAwait(false);
                if (response.StatusCode == 401) RequireLogin(token, epoch);
                return response;
            }, cancellationToken);
        }

        /// <summary>Rotate the credentials explicitly, for example before resuming gameplay.</summary>
        public Task<bool> RefreshAsync(CancellationToken cancellationToken = default) =>
            RunAsync(async (token, epoch) => await Refresh(GetCredentials(token, epoch), token, epoch).ConfigureAwait(false) != null, cancellationToken);

        /// <summary>Clear the local session and cancel in-flight work immediately. True means the server confirmed revocation.</summary>
        public Task<bool> LogoutAsync(CancellationToken cancellationToken = default)
        {
            CancellationTokenSource previous;
            CancellationTokenSource logout;
            Credentials current;
            long epoch;
            lock (gate)
            {
                ThrowIfDisposed();
                previous = lifetime;
                lifetime = new CancellationTokenSource();
                logout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken);
                current = credentials;
                credentials = null;
                state = GameServerSessionState.SignedOut;
                epoch = ++revision;
            }
            CancelAndDispose(previous);
            return RunAsync(async (token, _) =>
            {
                if (current == null) return false;
                var response = await Post(logoutUri, RefreshPayload(current), null, token).ConfigureAwait(false);
                return response.IsSuccess;
            }, logout, epoch);
        }

        public void Dispose()
        {
            CancellationTokenSource previous;
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                revision++;
                credentials = null;
                state = GameServerSessionState.SignedOut;
                previous = lifetime;
            }
            CancelAndDispose(previous);
        }

        private async Task<Credentials> Refresh(Credentials current, CancellationToken token, long epoch)
        {
            try
            {
                Credentials next = ReadCredentials(await Post(refreshUri, RefreshPayload(current), null, token).ConfigureAwait(false));
                if (next == null || !string.Equals(next.UserId, current.UserId, StringComparison.Ordinal))
                {
                    RequireLogin(token, epoch);
                    return null;
                }
                SetCredentials(next, GameServerSessionState.SignedIn, token, epoch);
                return next;
            }
            catch
            {
                // The server may have rotated the token even if the client missed the response.
                lock (gate)
                    if (revision == epoch && ReferenceEquals(credentials, current))
                    {
                        credentials = null;
                        state = GameServerSessionState.ReauthenticationRequired;
                    }
                throw;
            }
        }

        private async Task<GameServerHttpResponse> Post(Uri uri, string payload, string bearer, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var response = await transport.PostAsync(uri, payload, bearer, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return response;
        }

        private Task<T> RunAsync<T>(Func<CancellationToken, long, Task<T>> run, CancellationToken cancellationToken)
        {
            CancellationTokenSource linked;
            long epoch;
            lock (gate)
            {
                ThrowIfDisposed();
                linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken);
                epoch = revision;
            }
            return RunAsync(run, linked, epoch);
        }

        private async Task<T> RunAsync<T>(Func<CancellationToken, long, Task<T>> run, CancellationTokenSource linked, long epoch)
        {
            using (linked)
            {
                await serial.WaitAsync(linked.Token).ConfigureAwait(false);
                try
                {
                    lock (gate) CheckOperation(linked.Token, epoch);
                    var result = await run(linked.Token, epoch).ConfigureAwait(false);
                    lock (gate) CheckOperation(linked.Token, epoch);
                    return result;
                }
                finally { serial.Release(); }
            }
        }

        private Credentials GetCredentials(CancellationToken token, long epoch)
        {
            lock (gate)
            {
                CheckOperation(token, epoch);
                return credentials ?? throw new InvalidOperationException("An authenticated game-server session is required.");
            }
        }

        private void RequireLogin(CancellationToken token, long epoch) =>
            SetCredentials(null, GameServerSessionState.ReauthenticationRequired, token, epoch);

        private void SetCredentials(Credentials next, GameServerSessionState nextState, CancellationToken token, long epoch)
        {
            lock (gate)
            {
                CheckOperation(token, epoch);
                credentials = next;
                state = nextState;
            }
        }

        private static Credentials ReadCredentials(GameServerHttpResponse response)
        {
            if (!response.IsSuccess || string.IsNullOrEmpty(response.Body) ||
                !SimpleJson.SimpleJson.TryDeserializeObject(response.Body, out var value) || !(value is JsonObject json))
                return null;
            string Field(string key) => json.TryGetValue(key, out var field) ? field as string : null;
            var next = new Credentials { UserId = Field("platformUid"), Access = Field("platformToken"), Refresh = Field("refreshToken") };
            return string.IsNullOrWhiteSpace(next.UserId) || string.IsNullOrWhiteSpace(next.Access) ||
                string.IsNullOrWhiteSpace(next.Refresh) ? null : next;
        }

        private static string RefreshPayload(Credentials current) =>
            new JsonObject { ["refreshToken"] = current.Refresh }.ToString();

        private Uri Resolve(string path)
        {
            if (string.IsNullOrWhiteSpace(path) ||
                (!path.StartsWith("/", StringComparison.Ordinal) && Uri.TryCreate(path, UriKind.Absolute, out _)) ||
                path.StartsWith("//", StringComparison.Ordinal) || path.Contains("\\") ||
                !Uri.TryCreate(baseUri, path, out var target) || target.Scheme != baseUri.Scheme ||
                !string.Equals(target.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase) ||
                target.Port != baseUri.Port || !string.IsNullOrEmpty(target.Fragment))
                throw new ArgumentException("Use a relative route on the configured game server.", nameof(path));
            return target;
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(GameServerSession));
        }

        private void CheckOperation(CancellationToken token, long epoch)
        {
            token.ThrowIfCancellationRequested();
            if (epoch != revision) throw new OperationCanceledException("The game-server session was replaced.");
        }

        private static void CancelAndDispose(CancellationTokenSource source)
        {
            try { source.Cancel(); }
            finally { source.Dispose(); }
        }
    }
}
