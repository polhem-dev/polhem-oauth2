// The popup side of Polhem.OAuth2.Wasm, imported by BrowserPopupWindow.cs. The callback page (callback.js) hands its URL
// back through window.opener and through a BroadcastChannel of the same origin; the first callback with the expected
// state wins. The opener alone is not enough, because a provider's Cross-Origin-Opener-Policy can sever it.

const channelName = "polhem-oauth2-callback";
const messageType = "polhem-oauth2-callback";
const pollMilliseconds = 500;

// When the popup reports closed, the callback may still be on its way: the callback page closes itself right after it
// posts, and a BroadcastChannel delivers its message asynchronously.
const closedGraceMilliseconds = 1000;

function stateOf(url) {
    return url.searchParams.get("state") ?? new URLSearchParams(url.hash.slice(1)).get("state");
}

// Begins a sign-in in an empty popup of this origin and returns its session. The popup is navigated to the provider only
// by navigate, so that the caller can release its own handle of the popup while the popup is still of this origin.
export function begin(popup, authorizationUrl) {
    const expectedState = new URL(authorizationUrl).searchParams.get("state");
    const channel = new BroadcastChannel(channelName);
    const session = { popup, authorizationUrl, redirect: null };
    let settled = false;
    let poll = 0;
    let grace = 0;

    session.promise = new Promise(resolve => {
        const onMessage = event => {
            if (event.origin === location.origin && event.source === popup) {
                accept(event.data);
            }
        };

        const finish = value => {
            if (settled) {
                return;
            }
            settled = true;
            clearInterval(poll);
            clearTimeout(grace);
            channel.close();
            window.removeEventListener("message", onMessage);
            if (!popup.closed) {
                popup.close();
            }
            resolve(value);
        };

        // Only the callback of this sign-in counts: a callback page in another tab of the same origin posts to the same
        // channel. The client checks the state again before it exchanges the code.
        const accept = data => {
            if (data?.type !== messageType || typeof data.url !== "string" || expectedState === null) {
                return;
            }
            let url;
            try {
                url = new URL(data.url);
            } catch {
                return;
            }
            const redirect = session.redirect;
            if (redirect !== null && url.origin === redirect.origin && url.pathname === redirect.pathname
                && stateOf(url) === expectedState) {
                finish(data.url);
            }
        };

        channel.onmessage = event => accept(event.data);
        window.addEventListener("message", onMessage);
        poll = setInterval(() => {
            if (popup.closed && grace === 0) {
                grace = setTimeout(() => finish(null), closedGraceMilliseconds);
            }
        }, pollMilliseconds);
        session.abort = () => finish(null);
    });

    return session;
}

// Starts listening for the callback page at the redirect URL, then navigates the popup to the provider. Listening starts
// before the navigation, so that a provider that redirects at once cannot answer before anyone listens.
export function navigate(session, redirectUrl) {
    session.redirect = new URL(redirectUrl);
    session.popup.location.href = session.authorizationUrl;
}

export function wait(session) {
    return session.promise;
}

export function abort(session) {
    session.abort();
}

export function close(popup) {
    if (!popup.closed) {
        popup.close();
    }
}
