// The account pages' script. A button that names a password field (data-generates) fills it with a random password and
// shows it, so it can be kept; without the script the button stays hidden and the page works as it is.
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
})();
