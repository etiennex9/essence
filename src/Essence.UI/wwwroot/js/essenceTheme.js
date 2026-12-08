// The light or dark theme, set on <html data-theme> before the page first paints: a classic script in each host page's
// head (Essence.Web's and Essence.Mobile's index.html), not a module, so it runs before the body does. The choice made in
// Settings (ThemeSetting.cs) is kept here too, in localStorage, for this script to read at the next start; the Android app
// keeps it in its own preferences as well, and the page writes it back here once Blazor starts (ThemeSetting.LoadAsync).
// "light" or "dark" overrides the device; anything else follows it. essence.css and essenceMap.js read only data-theme.
(() => {
    const KEY = "essence.theme";
    const deviceDark = window.matchMedia("(prefers-color-scheme: dark)");

    let choice = null;
    // The device's theme as the host app says it (MainPage.ShowDeviceTheme), over prefers-color-scheme: in the Android app,
    // the WebView's keeps the theme last chosen until the device itself next changes.
    let device = null;
    try {
        choice = localStorage.getItem(KEY);
    } catch {
        // Storage blocked: the device's theme.
    }

    function apply() {
        const dark = choice === "dark" || (choice !== "light" && (device ?? deviceDark.matches));
        document.documentElement.dataset.theme = dark ? "dark" : "light";
    }

    deviceDark.addEventListener("change", apply);
    apply();

    window.essenceTheme = {
        set(value) {
            choice = value === "light" || value === "dark" ? value : null;
            try {
                if (choice) {
                    localStorage.setItem(KEY, choice);
                } else {
                    localStorage.removeItem(KEY);
                }
            } catch {
                // Not kept: the next start follows the device until the page applies the choice again.
            }

            apply();
        },
        device(value) {
            device = value === "dark" ? true : value === "light" ? false : null;
            apply();
        },
    };
})();
