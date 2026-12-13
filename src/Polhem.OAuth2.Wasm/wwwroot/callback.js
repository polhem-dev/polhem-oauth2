// The callback page of Polhem.OAuth2.Wasm: the provider redirects the popup here. The page hands its URL, which carries
// the authorization response, back to the page that opened the popup, and closes. It posts to the opener, restricted to
// this origin, and to a BroadcastChannel, which reaches only pages of this origin, in case the provider severed the opener.
// The URL is not stored anywhere.

const message = { type: "polhem-oauth2-callback", url: location.href };

const channel = new BroadcastChannel("polhem-oauth2-callback");
channel.postMessage(message);
channel.close();

if (window.opener) {
    window.opener.postMessage(message, location.origin);
}

window.close();
