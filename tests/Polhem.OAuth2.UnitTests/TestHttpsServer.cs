using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// An HTTPS server on a port of its own, reachable as <c>127.0.0.1</c> and <c>localhost</c>, that records the requests and answers
    /// each one through a function. The tests use it for what only a real handler shows, such as what it does on a redirect.
    /// </summary>
    internal sealed class TestHttpsServer : IDisposable
    {
        private static readonly Lazy<X509Certificate2> s_certificate = new(CreateCertificate);

        private readonly object _gate = new();
        private readonly List<ReceivedRequest> _requests = [];
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly Func<ReceivedRequest, string> _answer;

        /// <summary>
        /// Starts the server.
        /// </summary>
        /// <param name="answer">
        /// Returns the status line and the headers of a response without a body, separated by <c>\r\n</c>, such as <c>401 Unauthorized</c>.
        /// </param>
        public TestHttpsServer(Func<ReceivedRequest, string> answer)
        {
            _answer = answer;
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = AcceptAsync();
        }

        public int Port { get; }

        public Uri Origin => GetUri("127.0.0.1", string.Empty);

        public IReadOnlyList<ReceivedRequest> Requests
        {
            get
            {
                lock (_gate)
                {
                    return [.. _requests];
                }
            }
        }

        /// <summary>
        /// Creates the platform's handler, which follows redirects as it does by default and trusts the server.
        /// </summary>
        public static HttpClientHandler CreateHandler()
        {
            var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true };
#if NET
            // The handler of iOS and Mac Catalyst always uses the proxy of the system, and throws when it is told not to.
            if (OperatingSystem.IsIOS())
                return handler;
#endif
            handler.UseProxy = false;
            return handler;
        }

        public Uri GetUri(string host, string path)
        {
            return new UriBuilder(Uri.UriSchemeHttps, host, Port, path).Uri;
        }

        public void Dispose()
        {
            _listener.Stop();
        }

        private async Task AcceptAsync()
        {
            while (true)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync();
                }
                catch (Exception ex) when (ex is ObjectDisposedException or SocketException or InvalidOperationException)
                {
                    return;
                }
                _ = ServeAsync(client);
            }
        }

        private async Task ServeAsync(TcpClient client)
        {
            using (client)
            {
                try
                {
                    using var stream = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
                    await stream.AuthenticateAsServerAsync(s_certificate.Value, clientCertificateRequired: false, SslProtocols.Tls12, checkCertificateRevocation: false);
                    var request = await ReadAsync(stream);
                    lock (_gate)
                    {
                        _requests.Add(request);
                    }
                    byte[] response = Encoding.ASCII.GetBytes("HTTP/1.1 " + _answer(request) + "\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(response, CancellationToken.None);
                    await stream.FlushAsync();
                }
                catch (Exception ex) when (ex is IOException or AuthenticationException)
                {
                    // The client closed the connection. The test sees that the request is missing.
                }
            }
        }

        private static async Task<ReceivedRequest> ReadAsync(Stream stream)
        {
            var received = new List<byte>();
            var buffer = new byte[4096];
            int headerLength = -1;
            int contentLength = 0;
            string head = string.Empty;
            while (headerLength < 0 || received.Count < headerLength + contentLength)
            {
                int count = await stream.ReadAsync(buffer, CancellationToken.None);
                if (count == 0)
                    throw new IOException("The connection was closed.");
                received.AddRange(buffer.Take(count));
                if (headerLength >= 0)
                    continue;

                string text = Encoding.ASCII.GetString([.. received]);
                int end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (end < 0)
                    continue;
                head = text.Substring(0, end);
                headerLength = end + 4;
                contentLength = int.Parse(GetHeader(head, "Content-Length") ?? "0", CultureInfo.InvariantCulture);
                // .NET Framework waits for this answer before it sends the body of a request.
                if (GetHeader(head, "Expect") is not null)
                {
                    byte[] proceed = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                    await stream.WriteAsync(proceed, CancellationToken.None);
                    await stream.FlushAsync();
                }
            }

            string[] requestLine = head.Split('\r')[0].Split(' ');
            string body = Encoding.ASCII.GetString(received.Skip(headerLength).ToArray());
            return new ReceivedRequest(requestLine[0], requestLine[1], GetHeader(head, "Authorization"), body);
        }

        private static string? GetHeader(string head, string name)
        {
            return head.Split(["\r\n"], StringSplitOptions.None)
                .Where(line => line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))
                .Select(line => line.Substring(name.Length + 1).Trim())
                .FirstOrDefault();
        }

        private static X509Certificate2 CreateCertificate()
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            // The TLS implementations of Windows and macOS need the key in a form that they can load, which a PKCS#12 round trip gives.
            byte[] exported = certificate.Export(X509ContentType.Pkcs12);
#if NET10_0_OR_GREATER
            return X509CertificateLoader.LoadPkcs12(exported, null);
#else
            return new X509Certificate2(exported);
#endif
        }

        public sealed class ReceivedRequest(string method, string path, string? authorization, string body)
        {
            public string Method { get; } = method;

            public string Path { get; } = path;

            public string? Authorization { get; } = authorization;

            public string Body { get; } = body;
        }
    }
}
