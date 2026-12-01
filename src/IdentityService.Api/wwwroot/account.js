// The account pages' script. A button that names a password field (data-generates) fills it with a random password and
// shows it, so it can be kept; a button that creates a passkey has the device make it. Without the script the buttons stay
// hidden and the pages work as they are — but for a passkey, which only a script can ask a device for.
(() => {
    // 32 letters and digits — no l, o, 0 or 1, which look alike — so a byte picks one without bias (256 is 8 times 32).
    const alphabet = "abcdefghijkmnpqrstuvwxyz23456789";
    const groups = 4;
    const groupLength = 5;

    // 20 random characters, about 100 bits, in groups of five: easy to read, type and keep.
    function randomPassword() {
        const bytes = crypto.getRandomValues(new Uint8Array(groups * groupLength));
        const characters = Array.from(bytes, byte => alphabet[byte % alphabet.length]);
        return Array.from({ length: groups }, (_, group) =>
            characters.slice(group * groupLength, (group + 1) * groupLength).join("")).join("-");
    }

    for (const button of document.querySelectorAll("button[data-generates]")) {
        const field = document.getElementById(button.dataset.generates);
        button.hidden = false;
        button.addEventListener("click", () => {
            field.value = randomPassword();
            field.type = "text";
            field.select();
        });
    }

    // A button that creates a passkey (data-creates-passkey names where the key's options come from) has the device make
    // the key and submits its form with what the device returned. Its form's fields — the link's token and the anti-forgery
    // token — ask for the options; without WebAuthn's JSON support the button stays hidden.
    for (const button of document.querySelectorAll("button[data-creates-passkey]")) {
        if (!window.PublicKeyCredential?.parseCreationOptionsFromJSON) {
            continue;
        }

        const form = button.form;
        const status = document.getElementById(button.dataset.status);
        button.hidden = false;
        button.addEventListener("click", async () => {
            status.hidden = true;
            try {
                const response = await fetch(button.dataset.createsPasskey, { method: "POST", body: new FormData(form) });
                if (!response.ok) {
                    throw new Error("the link no longer works");
                }

                const options = PublicKeyCredential.parseCreationOptionsFromJSON(await response.json());
                const credential = await navigator.credentials.create({ publicKey: options });
                form.elements.credentialJson.value = JSON.stringify(credential);
                form.submit();
            } catch (error) {
                status.textContent = `The passkey was not created: ${error.message}`;
                status.hidden = false;
            }
        });
    }

    // A button that signs in with a passkey (data-signs-in-with-passkey names where the sign-in's options come from) has
    // the device sign them with a key it keeps for this site and submits its form with what the device returned.
    for (const button of document.querySelectorAll("button[data-signs-in-with-passkey]")) {
        if (!window.PublicKeyCredential?.parseRequestOptionsFromJSON) {
            continue;
        }

        const form = button.form;
        const status = document.getElementById(button.dataset.status);
        button.hidden = false;
        button.addEventListener("click", async () => {
            status.hidden = true;
            try {
                const response = await fetch(button.dataset.signsInWithPasskey, { method: "POST", body: new FormData(form) });
                if (!response.ok) {
                    throw new Error("try again");
                }

                const options = PublicKeyCredential.parseRequestOptionsFromJSON(await response.json());
                const credential = await navigator.credentials.get({ publicKey: options });
                form.elements.credentialJson.value = JSON.stringify(credential);
                form.submit();
            } catch (error) {
                status.textContent = `No sign-in with a passkey: ${error.message}`;
                status.hidden = false;
            }
        });
    }
})();
