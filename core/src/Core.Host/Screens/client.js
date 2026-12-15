// The client layer of the screens (decision 0084): swaps a region the markup declares, moves the focus after it,
// fires a shortcut the markup declares and sends the draft of a form where the markup says. It decides nothing: every rule of the system answers on the server.
(function () {
    "use strict";

    // The header of a phone folds its menu behind a button only where this script runs, so a page without it keeps every way in sight; and the page learns
    // the height the header has, so what takes the focus is never left under it.
    document.documentElement.classList.add("scripted");

    function measureHeader() {
        var header = document.querySelector(".header");
        var sticks = header && getComputedStyle(header).position === "sticky";
        document.documentElement.style.setProperty("--header-measured", sticks ? header.getBoundingClientRect().height + 16 + "px" : "1rem");
    }

    document.addEventListener("DOMContentLoaded", measureHeader);
    window.addEventListener("resize", measureHeader);

    document.addEventListener("click", function (event) {
        var toggle = event.target instanceof Element ? event.target.closest(".header__toggle") : null;
        var header = toggle && toggle.closest(".header");
        if (!header) {
            return;
        }
        var open = !header.hasAttribute("data-open");
        header.toggleAttribute("data-open", open);
        toggle.setAttribute("aria-expanded", String(open));
        measureHeader();
    });

    // A key typed in a field that takes text belongs to the field; a box to mark, a choice or a button takes no text, so a shortcut still fires there.
    var TEXT_FIELDS = ["TEXTAREA", "SELECT"];
    var INPUTS_WITHOUT_TEXT = ["checkbox", "radio", "button", "submit", "reset", "range", "color", "file", "image"];

    function typing(target) {
        if (!(target instanceof Element)) {
            return false;
        }
        if (target.tagName === "INPUT") {
            return INPUTS_WITHOUT_TEXT.indexOf(target.type) < 0;
        }
        return TEXT_FIELDS.indexOf(target.tagName) >= 0 || target.isContentEditable;
    }

    function focusIn(region) {
        var selector = region.getAttribute("data-focus");
        var target = (selector && region.querySelector(selector)) || region;
        target.focus();
    }

    function swapIn(id, received) {
        var region = received.getElementById(id);
        var current = document.getElementById(id);
        if (!region || !current) {
            return false;
        }
        current.replaceWith(document.adoptNode(region));
        focusIn(region);
        return true;
    }

    // The server always answers the whole page; an answer without the region is shown whole, frame and all; a redirect is followed by a plain load of where it points.
    // Once the server answered, the request is never sent again: it has already done what was asked.
    function showWhole(response, received) {
        if (response.redirected) {
            location.assign(response.url);
            return;
        }
        document.replaceChild(document.adoptNode(received.documentElement), document.documentElement);
        (document.getElementById("content") || document.body).focus();
    }

    // A swap a GET made changes what the page shows, so the address takes it (decision 0051): going back, and sharing the address, give the same region.
    // The entry the page was loaded on is marked with its region as well, so that going back to it restores the region as it was.
    function remember(id, url) {
        if (!history.state) {
            history.replaceState({ swap: id }, "", location.href);
        }
        history.pushState({ swap: id }, "", url);
    }

    // When nothing reached back from the server, only a request that changes nothing is sent again, as a plain load: going back loads its address again;
    // an answer that could not be read or put in place is not sent again either, and the region only stops waiting.
    // A request that changes nothing puts its address in the history once its region is swapped in, and only then; going back adds nothing.
    // A region changes only after the draft on its way arrived: the draft takes the boxes the page shows, so changing them first would lose the last mark.
    function request(url, init, id, back) {
        var plain = init.method === "GET";
        var region = document.getElementById(id);
        if (region) {
            region.setAttribute("aria-busy", "true");
        }
        if (draft.sending || draft.waiting) {
            draft.swap = { url: url, init: init, id: id, back: back };
            sendDraft();
            return;
        }
        if (draft.notice) {
            draft.notice.textContent = "";
            draft.notice = null;
        }
        // The request asks for a page, as the browser would, so that the server answers a refusal or a failure with a page and never with a blank.
        init.credentials = "same-origin";
        init.headers = { Accept: "text/html" };
        var settle = function () {
            var after = document.getElementById(id);
            if (after) {
                after.removeAttribute("aria-busy");
            }
        };
        fetch(url, init).then(function (response) {
            return response.text().then(function (html) {
                var received = new DOMParser().parseFromString(html, "text/html");
                if (!swapIn(id, received)) {
                    showWhole(response, received);
                } else if (plain && !back) {
                    remember(id, response.redirected ? response.url : url);
                }
                return false;
            });
        }, function () {
            return true;
        }).then(function (failed) {
            settle();
            if (failed && back) {
                location.reload();
            } else if (failed && plain) {
                location.assign(url);
            }
        }, settle);
    }

    // A form that declares a waiting notice says, while it is on its way, that the answer is coming, and is not sent a second time meanwhile.
    // The text is the server's; the layer only shows it, and knows nothing of why the answer takes long.
    document.addEventListener("submit", function (event) {
        var form = event.target;
        var slot = form instanceof HTMLFormElement && form.hasAttribute("data-wait") ? document.getElementById(form.getAttribute("data-wait")) : null;
        if (!slot) {
            return;
        }
        if (form.getAttribute("aria-busy") === "true") {
            event.preventDefault();
            return;
        }
        form.setAttribute("aria-busy", "true");
        slot.textContent = slot.getAttribute("data-wait-text");
    });

    // A form that declares where its draft is kept sends what it has there, in the background, at each change: one sending at a time, the last change always the last to go.
    // Nothing on the page waits for the answer. What the connection dropped waits for the next change, for the connection to be back or for the page to close. The form itself
    // leaves only after its last change arrived: leaving with the connection down would take the page away, and with it what was marked since.
    var draft = { waiting: null, sending: null, held: null, swap: null, notice: null };
    var DRAFT_LIMIT = 30000;

    function release(form) {
        form.removeAttribute("aria-busy");
        var slot = document.getElementById(form.getAttribute("data-wait"));
        if (slot) {
            slot.textContent = "";
        }
        return slot;
    }

    // What waited for the draft goes once it arrived. With the connection down the page stays as it is, with what was marked and the notice of the form;
    // only going back loads its address again, as any swap that failed does.
    function answerHeld(form, dropped) {
        var held = draft.held;
        var swap = draft.swap;
        if (!held && !swap) {
            return;
        }
        draft.held = null;
        draft.swap = null;
        var slot = release(form);
        if (dropped) {
            var region = swap && document.getElementById(swap.id);
            if (region) {
                region.removeAttribute("aria-busy");
            }
            if (slot) {
                slot.textContent = slot.getAttribute("data-wait-dropped");
                draft.notice = slot;
            }
            if (swap && swap.back) {
                location.reload();
            }
        } else if (held) {
            held.form.requestSubmit(held.submitter);
        } else {
            request(swap.url, swap.init, swap.id, swap.back);
        }
    }

    function sendDraft() {
        if (draft.sending || !draft.waiting) {
            return;
        }
        var next = draft.waiting;
        var sending = new AbortController();
        // A server that never answers counts as the connection down, so that nothing waits for it for ever.
        var limit = setTimeout(function () { sending.abort(); }, DRAFT_LIMIT);
        var settle = function (dropped) {
            if (draft.sending !== sending) {
                return;
            }
            clearTimeout(limit);
            draft.sending = null;
            if (draft.waiting) {
                sendDraft();
                return;
            }
            if (dropped) {
                draft.waiting = next;
            }
            answerHeld(next.form, dropped);
        };
        draft.waiting = null;
        draft.sending = sending;
        fetch(next.url, { method: "PUT", body: next.body, credentials: "same-origin", keepalive: true, signal: sending.signal }).then(
            function () { settle(false); },
            function () { settle(true); });
    }

    document.addEventListener("change", function (event) {
        // A box over the text belongs to the form from outside it.
        var form = event.target.form;
        if (!form || !form.hasAttribute("data-draft")) {
            return;
        }
        draft.waiting = { form: form, url: form.getAttribute("data-draft"), body: new URLSearchParams(new FormData(form)) };
        sendDraft();
    });

    window.addEventListener("online", sendDraft);

    window.addEventListener("pagehide", function () {
        draft.held = null;
        draft.swap = null;
        if (draft.waiting) {
            if (draft.sending) {
                draft.sending.abort();
            }
            draft.sending = null;
            sendDraft();
        }
    });

    document.addEventListener("submit", function (event) {
        var form = event.target;
        if (!(form instanceof HTMLFormElement) || !form.hasAttribute("data-draft") || event.defaultPrevented || !(draft.sending || draft.waiting)) {
            return;
        }
        event.preventDefault();
        draft.held = { form: form, submitter: event.submitter };
        sendDraft();
    });

    // A page brought back from the history of the browser is no longer waiting for anything.
    window.addEventListener("pageshow", function (event) {
        if (!event.persisted) {
            return;
        }
        document.querySelectorAll("form[data-wait][aria-busy]").forEach(release);
    });

    document.addEventListener("submit", function (event) {
        var form = event.target;
        var id = form instanceof HTMLFormElement ? form.getAttribute("data-swap") : null;
        if (!id || event.defaultPrevented) {
            return;
        }
        event.preventDefault();
        var method = (form.getAttribute("method") || "get").toUpperCase();
        var data = new FormData(form, event.submitter);
        var url = form.getAttribute("action") || location.href;
        var init = { method: method };
        if (method === "GET") {
            url = url.split("?")[0] + "?" + new URLSearchParams(data).toString();
        } else {
            init.body = new URLSearchParams(data);
        }
        request(url, init, id, false);
    });

    document.addEventListener("click", function (event) {
        var link = event.target instanceof Element ? event.target.closest("a[data-swap]") : null;
        if (!link || event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) {
            return;
        }
        event.preventDefault();
        request(link.href, { method: "GET" }, link.getAttribute("data-swap"), false);
    });

    // Going back or forth to an entry a swap made asks the server for that address again and swaps the same region, without a new entry;
    // an entry the layer did not make, such as the jump to the content, is the browser's own.
    window.addEventListener("popstate", function (event) {
        var id = event.state && event.state.swap;
        if (!id) {
            return;
        }
        request(location.href, { method: "GET" }, id, true);
    });

    // The key of a control the page is not showing does nothing: what it would change is out of sight.
    document.addEventListener("keydown", function (event) {
        if (event.defaultPrevented || event.ctrlKey || event.metaKey || event.altKey || event.repeat || typing(event.target)) {
            return;
        }
        var matches = document.querySelectorAll("[data-shortcut]");
        for (var i = 0; i < matches.length; i++) {
            if (matches[i].getAttribute("data-shortcut") === event.key && !matches[i].disabled && matches[i].getClientRects().length > 0) {
                event.preventDefault();
                matches[i].click();
                return;
            }
        }
    });
})();
