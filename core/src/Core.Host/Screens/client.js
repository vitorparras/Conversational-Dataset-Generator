// The client layer of the screens (decision 0112): swaps a region the markup declares, moves the focus after it,
// fires a shortcut the markup declares and sends the draft of a form where the markup says. It decides nothing: every rule of the system answers on the server.
(function () {
    "use strict";

    // The style sheet folds the menu of a phone behind a button, which this script opens and closes; and the page learns the height the header has, so what
    // takes the focus is never left under it.
    function measureHeader() {
        var header = document.querySelector(".header");
        var sticks = header && getComputedStyle(header).position === "sticky";
        document.documentElement.style.setProperty("--header-measured", sticks ? header.getBoundingClientRect().height + 16 + "px" : "1rem");
    }

    function showMenu(toggle, open) {
        toggle.closest(".header").toggleAttribute("data-open", open);
        toggle.setAttribute("aria-expanded", String(open));
        measureHeader();
    }

    // The markup brings a link to the menu, which opens it by the address when this script does not arrive; here it becomes the button, open if the link was already followed.
    // A page put in place of another starts with the menu folded: the address is still the one of the page before, whose menu the person may have closed.
    function takeToggle(followed) {
        var toggle = document.querySelector(".header__toggle");
        if (toggle) {
            toggle.setAttribute("role", "button");
            showMenu(toggle, followed && location.hash === toggle.hash);
        }
    }

    function toggleOf(event) {
        return event.target instanceof Element ? event.target.closest(".header__toggle") : null;
    }

    document.addEventListener("DOMContentLoaded", measureHeader);
    document.addEventListener("DOMContentLoaded", function () { follow(60); });
    document.addEventListener("DOMContentLoaded", function () { takeToggle(true); });
    window.addEventListener("resize", measureHeader);

    document.addEventListener("click", function (event) {
        var toggle = toggleOf(event);
        if (toggle) {
            event.preventDefault();
            showMenu(toggle, !toggle.closest(".header").hasAttribute("data-open"));
        }
    });

    // The space presses a button and not a link, so here it is pressed by hand.
    document.addEventListener("keydown", function (event) {
        var toggle = event.key === " " ? toggleOf(event) : null;
        if (toggle) {
            event.preventDefault();
            if (!event.repeat) {
                toggle.click();
            }
        }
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

    // What the page says in place outside the region changes only its words, since a screen reader says the change of a text it already had and not a new one.
    function sayInPlace(received) {
        document.querySelectorAll("[data-live]").forEach(function (said) {
            var now = received.getElementById(said.id);
            if (now && now.textContent !== said.textContent) {
                said.textContent = now.textContent;
            }
        });
    }

    function swapIn(id, received) {
        var region = received.getElementById(id);
        var current = document.getElementById(id);
        if (!region || !current) {
            return false;
        }
        // What the person unfolded stays unfolded; the box of a filter is not of these, since its address says whether it is open.
        region.querySelectorAll("details.more[id]").forEach(function (folded) {
            var before = document.getElementById(folded.id);
            folded.open = folded.open || Boolean(before && before.open);
        });
        current.replaceWith(document.adoptNode(region));
        draft.page += 1;
        focusIn(region);
        sayInPlace(received);
        return true;
    }

    // Takes what changed and leaves the focus and the history alone. It asks only while it is seen, and 60 times, so that a page left open does not keep the session alive.
    function follow(left) {
        if (!left || !document.querySelector("[data-follow]")) {
            return;
        }
        setTimeout(function () {
            if (document.hidden) {
                follow(left);
                return;
            }
            fetch(location.href, { credentials: "same-origin", headers: { Accept: "text/html" } }).then(function (response) {
                return response.status < 500 ? response.text() : Promise.reject(new Error("The server failed."));
            }).then(function (html) {
                var received = new DOMParser().parseFromString(html, "text/html");
                var region = document.querySelector("[data-follow]");
                var now = region && received.getElementById(region.id);
                if (now) {
                    if (now.outerHTML !== region.outerHTML) {
                        var focused = region.contains(document.activeElement) && document.activeElement.id;
                        region.replaceWith(document.adoptNode(now));
                        var again = focused && document.getElementById(focused);
                        if (again) {
                            again.focus();
                        }
                    }
                    sayInPlace(received);
                } else if (region) {
                    // The page is on its way out, and another turn would only start its load again.
                    left = 1;
                    location.reload();
                }
            }).finally(function () { follow(left - 1); }).catch(function () { /* The next turn asks again. */ });
        }, 5000);
    }

    // The server always answers the whole page; an answer without the region is shown whole, frame and all; a redirect is followed by a plain load of where it points.
    // Once the server answered, the request is never sent again: it has already done what was asked.
    function showWhole(response, received) {
        if (response.redirected) {
            location.assign(response.url);
            return;
        }
        document.replaceChild(document.adoptNode(received.documentElement), document.documentElement);
        takeToggle(false);
        (document.getElementById("content") || document.body).focus();
    }

    // A swap a GET made changes what the page shows, so the address takes it (decision 0051): going back, and sharing the address, give the same region.
    // The address the page already has adds no entry. The entry the page was loaded on is marked with its region as well, so that going back to it restores the region as it was.
    function remember(id, url) {
        if (!history.state) {
            history.replaceState({ swap: id }, "", location.href);
        }
        if (new URL(url, location.href).href !== location.href) {
            history.pushState({ swap: id }, "", url);
        }
    }

    // The address asked names the form the page has, so that what is opened next counts for it; the one in the history never does.
    function ofTheForm(url, form) {
        var asked = new URL(url, location.href);
        new URLSearchParams(form.getAttribute("data-query") || "").forEach(function (value, name) { asked.searchParams.set(name, value); });
        return asked.href;
    }

    // When nothing reached back from the server, only a request that changes nothing is sent again, as a plain load: going back loads its address again;
    // an answer that could not be read or put in place is not sent again either, and the region only stops waiting.
    // A request that changes nothing puts its address in the history once its region is swapped in, and only then; going back adds nothing.
    // A region changes only after the draft on its way arrived, so that it shows the last mark; one that takes too long is left behind, and the region is then asked at once.
    function request(url, init, id, back, atOnce) {
        var plain = init.method === "GET";
        var region = document.getElementById(id);
        if (region) {
            region.setAttribute("aria-busy", "true");
        }
        var form = document.querySelector("form[data-draft]");
        if (form && !atOnce && (draft.sending || draft.waiting.length)) {
            // A form already waiting to leave takes the page with it, so it keeps its place.
            if (!draft.held || draft.held.swap) {
                draft.held = { form: form, swap: function (late) { request(url, init, id, back, late); }, back: back };
            }
            sendDraft();
            return;
        }
        if (form && form.getAttribute("aria-busy") !== "true") {
            release(form);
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
        fetch(plain && form ? ofTheForm(url, form) : url, init).then(function (response) {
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
    // Each change takes the place of the one before it that shows the same boxes; once a region was swapped, the one before still goes first, with the boxes only it has.
    // So it does once the field the form names changes, since what is marked from then on goes to another draft.
    // Two sendings may reach the server in any order, so each says its own: a count, under a name no other load of the page has, since every load counts from the start.
    var draft = { waiting: [], sending: null, held: null, page: 0, order: 0, name: crypto.getRandomValues(new Uint32Array(4)).join("-") };

    // How long a sending may take, in milliseconds.
    var SENDING_LIMIT = 10000;

    function release(form) {
        form.removeAttribute("aria-busy");
        var slot = document.getElementById(form.getAttribute("data-wait"));
        if (slot) {
            slot.textContent = "";
        }
        return slot;
    }

    // What waited for the draft, the form or a swap, goes once the sending ended. With the connection down the page stays as it is, with what was marked and the notice;
    // only going back loads its address again, as any swap that failed does. A swap does not wait past the limit of the sending.
    function answerHeld(dropped, late) {
        var held = draft.held;
        if (!held) {
            return;
        }
        draft.held = null;
        var slot = release(held.form);
        // Of two swaps asked meanwhile only the last one goes, and it marks its own region again.
        document.querySelectorAll("[data-region][aria-busy]").forEach(function (region) { region.removeAttribute("aria-busy"); });
        if (!dropped || (late && held.swap)) {
            if (held.swap) {
                held.swap(late);
            } else {
                held.form.requestSubmit(held.submitter);
            }
            return;
        }
        if (slot) {
            slot.textContent = slot.getAttribute("data-wait-dropped");
        }
        if (held.back) {
            location.reload();
        }
    }

    // The page loaded next waits for the sending the cookie of the person and the item names, its load and its number and never a mark, for as long as it may still be on its way.
    var AWAITED = 600;

    function nameSending(sent, seconds) {
        document.cookie = sent.cookie + "; Path=/; Max-Age=" + seconds + "; Secure; SameSite=Strict";
    }

    function sendDraft() {
        if (draft.sending || !draft.waiting.length) {
            return;
        }
        var next = draft.waiting.shift();
        var sending = new AbortController();
        var late = false;
        var limit = setTimeout(function () {
            late = true;
            sending.abort();
        }, SENDING_LIMIT);
        var settle = function (dropped) {
            clearTimeout(limit);
            if (draft.sending !== sending) {
                return;
            }
            draft.sending = null;
            var again = dropped && !(draft.waiting.length && draft.waiting[0].page === next.page);
            if (again) {
                draft.waiting.unshift(next);
            } else if (draft.waiting.length) {
                sendDraft();
                return;
            }
            answerHeld(dropped, late);
        };
        sending.page = next.page;
        draft.sending = sending;
        nameSending(next, AWAITED);
        fetch(next.url, { method: "PUT", body: next.body, credentials: "same-origin", keepalive: true, signal: sending.signal }).then(
            function (answer) {
                if (answer.ok && document.cookie.split("; ").indexOf(next.cookie) >= 0) {
                    nameSending(next, 0);
                }
                settle(false);
            },
            function () { settle(true); });
    }

    document.addEventListener("change", function (event) {
        // A box over the text belongs to the form from outside it.
        var form = event.target.form;
        if (!form || !form.hasAttribute("data-draft")) {
            return;
        }
        if (event.target.name === form.getAttribute("data-draft-apart")) {
            draft.page += 1;
        }
        if (draft.waiting.length && draft.waiting[draft.waiting.length - 1].page === draft.page) {
            draft.waiting.pop();
        }
        draft.order += 1;
        var body = new URLSearchParams(new FormData(form));
        var place = draft.name + ":" + draft.order;
        body.set(form.getAttribute("data-draft-order"), place);
        draft.waiting.push({ url: form.getAttribute("data-draft"), body: body, page: draft.page, cookie: form.getAttribute("data-draft-cookie") + "=" + place });
        sendDraft();
    });

    window.addEventListener("online", sendDraft);

    // Everything that waits goes at once, and a sending of the same boxes on its way gives its place to the last one.
    function sendAll() {
        while (draft.waiting.length) {
            if (draft.sending && draft.sending.page === draft.waiting[0].page) {
                draft.sending.abort();
            }
            draft.sending = null;
            sendDraft();
        }
    }

    // Before the next page is asked, so that a reload of this one already finds what was marked; and again as it closes, with what was dropped meanwhile.
    window.addEventListener("beforeunload", sendAll);

    window.addEventListener("pagehide", function () {
        draft.held = null;
        sendAll();
    });

    document.addEventListener("submit", function (event) {
        var form = event.target;
        if (!(form instanceof HTMLFormElement) || !form.hasAttribute("data-draft") || event.defaultPrevented || !(draft.sending || draft.waiting.length)) {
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
