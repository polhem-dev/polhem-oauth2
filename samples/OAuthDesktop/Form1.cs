using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using OAuthSamples;
using Polhem.OAuth2;

namespace OAuthDesktop
{
    public partial class Form1 : Form
    {
        private static readonly JsonSerializerOptions s_writeOptions = new() { WriteIndented = true };

        private static readonly string s_tokenFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Polhem.OAuth2", "OAuthDesktop");

        private readonly Dictionary<string, LoopbackOAuth2Client> _clients = new(StringComparer.Ordinal);
        private readonly Dictionary<string, TokenSession> _sessions = new(StringComparer.Ordinal);

        public Form1()
        {
            InitializeComponent();
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            try
            {
                foreach (var client in OAuthConfig.Load().GetClients(OAuthClientType.Desktop))
                    Register(client.ProviderName, client.Options);
            }
            catch (FileNotFoundException ex)
            {
                edtUserInfo.AppendText(ex.Message + "\r\n");
            }
            catch (InvalidDataException ex)
            {
                edtUserInfo.AppendText(ex.Message + "\r\n");
            }
            catch (JsonException ex)
            {
                edtUserInfo.AppendText($"{OAuthConfig.FileName} is not valid JSON: {ex.Message}\r\n");
            }
        }

        private void Register(string name, OAuth2OptionsBase options)
        {
            try
            {
                var client = new LoopbackOAuth2Client(options);
                _clients[name] = client;
                // Each client has a store of its own, because a refresh token works only for the client that it was issued to.
                _sessions[name] = new TokenSession(
                    client.RefreshTokenAsync, new ProtectedFileTokenStore(Path.Combine(s_tokenFolder, name + ".bin")));
            }
            catch (ArgumentException ex)
            {
                edtUserInfo.AppendText($"{name}: {ex.Message}\r\n");
            }
        }

        private async Task LoginAsync(string clientName)
        {
            if (!_clients.TryGetValue(clientName, out var client))
            {
                edtUserInfo.Text = $"{clientName} is not configured in {OAuthConfig.FileName}.";
                return;
            }

            var session = _sessions[clientName];
            try
            {
                if (await ContinueAsync(clientName, session))
                    return;

                edtUserInfo.Text = "Finish signing in in the browser.";
                var result = await client.SignInAsync();
                // The browser has the focus when the sign-in ends, so the form is brought back to the front.
                Activate();
                ShowResult(result);
                if (result.IsSuccess)
                    await session.StartAsync(result.Token);
            }
            catch (InvalidOperationException ex)
            {
                edtUserInfo.Text = ex.Message;
            }
            catch (SocketException ex)
            {
                edtUserInfo.Text = $"Cannot listen on the redirect URI: {ex.Message}";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
            {
                edtUserInfo.AppendText($"\r\nThe tokens were not kept: {ex.Message}");
            }
        }

        private async Task<bool> SignOutAsync(string clientName, TokenSession session)
        {
            try
            {
                await session.SignOutAsync();
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                edtUserInfo.Text = $"The tokens of {clientName} could not be deleted and are still in the file: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Continues an earlier sign-in, also one of an earlier run, when the user agrees.
        /// </summary>
        /// <param name="clientName">The name of the client.</param>
        /// <param name="session">The session of the client.</param>
        /// <returns>False when the user has to sign in.</returns>
        private async Task<bool> ContinueAsync(string clientName, TokenSession session)
        {
            try
            {
                if (!await session.IsSignedInAsync())
                    return false;
                if (MessageBox.Show(this, $"Continue the earlier sign-in to {clientName}? Choose No to sign out of it.", Text, MessageBoxButtons.YesNo) == DialogResult.No)
                    return !await SignOutAsync(clientName, session);
                string accessToken = await session.GetAccessTokenAsync();
                edtUserInfo.Text = $"Still signed in to {clientName}. The access token has {accessToken.Length} characters and works without a new sign-in.";
                return true;
            }
            catch (SignInRequiredException)
            {
                return false;
            }
            catch (CryptographicException)
            {
                // Another Windows user wrote the file. The sign-in replaces it.
                return false;
            }
            catch (Exception ex) when (ex is OAuth2Exception or HttpRequestException or OperationCanceledException or JsonException)
            {
                edtUserInfo.Text = $"The user stays signed in, but the token could not be refreshed: {ex.Message}";
                return true;
            }
        }

        private void ShowResult(AuthorizationResult result)
        {
            if (result.Exception != null)
            {
                edtUserInfo.Text = result.Exception.Message;
                return;
            }

            var userInfo = result.UserInfo;
            if (userInfo == null)
            {
                edtUserInfo.Text = string.Empty;
                return;
            }

            using var document = JsonDocument.Parse(userInfo.RawJson);
            string json = JsonSerializer.Serialize(document.RootElement, s_writeOptions);
            edtUserInfo.Text = $"ProviderName : {result.ProviderName}\r\n" +
                               $"UserID : {userInfo.UserId}\r\n" +
                               $"UserName : {userInfo.UserName}\r\n" +
                               $"Email : {userInfo.Email}\r\n" +
                               $"RawJson : \r\n{json}";
        }

        private async void btnGoogle_Click(object sender, EventArgs e)
        {
            await LoginAsync("Google");
        }

        private async void btnFacebook_Click(object sender, EventArgs e)
        {
            await LoginAsync("Facebook");
        }

        private async void btnLine_Click(object sender, EventArgs e)
        {
            await LoginAsync("Line");
        }

        private async void btnAzure_Click(object sender, EventArgs e)
        {
            await LoginAsync("Azure");
        }

        private async void btnAuth0_Click(object sender, EventArgs e)
        {
            await LoginAsync("Auth0");
        }

        private async void btnOkta_Click(object sender, EventArgs e)
        {
            await LoginAsync("Okta");
        }

        private async void btnGitHub_Click(object sender, EventArgs e)
        {
            await LoginAsync("GitHub");
        }
    }
}
