// Settings' pane (SettingsPanel.razor). Its About tab loads the changelog a month at a time: when the "Older versions"
// button at the end of the list comes near the bottom of the pane's body, .NET is asked for the next month.

const LOAD_AHEAD_PX = 200;

export function attachChangelog(more, dotnet) {
    const scroller = more.closest(".body");

    // Also called after each render: the observer only reports changes, and a short month can leave the button in view.
    function check() {
        if (!more.isConnected || more.hidden || more.getAttribute("aria-busy") === "true") {
            return;
        }

        if (more.getBoundingClientRect().top < scroller.getBoundingClientRect().bottom + LOAD_AHEAD_PX) {
            dotnet.invokeMethodAsync("LoadMore").catch(e => console.error(e));
        }
    }

    const observer = new IntersectionObserver(
        entries => {
            if (entries.some(e => e.isIntersecting)) {
                check();
            }
        },
        { root: scroller, rootMargin: `0px 0px ${LOAD_AHEAD_PX}px 0px` });
    observer.observe(more);

    return {
        refresh: check,
        dispose() {
            observer.disconnect();
        },
    };
}

// Another tab: its content starts at the top, not where the last one was scrolled to.
export function toTop(element) {
    const body = element?.closest(".body");
    if (body) {
        body.scrollTop = 0;
    }
}
