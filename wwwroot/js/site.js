// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

/* SkyPulse Airlines — interactions & micro-animations (part 1) */
(function () {
  "use strict";
  var $ = function (s, c) {
    return (c || document).querySelector(s);
  };
  var $$ = function (s, c) {
    return Array.prototype.slice.call((c || document).querySelectorAll(s));
  };
  var reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

  /* Navbar scroll state */
  var nav = $(".site-nav");
  function onScroll() {
    if (nav) nav.classList.toggle("is-scrolled", window.scrollY > 24);
  }
  onScroll();
  window.addEventListener("scroll", onScroll, { passive: true });

  /* Mobile nav */
  var toggle = $("[data-nav-toggle]"),
    menu = $("#navMenu");
  if (toggle && menu) {
    var setNav = function (open, restoreFocus) {
      menu.classList.toggle("open", open);
      toggle.classList.toggle("open", open);
      document.body.classList.toggle("nav-menu-open", open);
      toggle.setAttribute("aria-expanded", open ? "true" : "false");
      toggle.setAttribute(
        "aria-label",
        open ? "Close navigation menu" : "Open navigation menu",
      );
      if (!open && restoreFocus) toggle.focus();
    };
    toggle.addEventListener("click", function () {
      setNav(!menu.classList.contains("open"));
    });
    $$(".nav-links a", menu).forEach(function (a) {
      a.addEventListener("click", function () {
        setNav(false);
      });
    });
    document.addEventListener("keydown", function (e) {
      if (e.key === "Escape" && menu.classList.contains("open")) {
        e.preventDefault();
        setNav(false, true);
      }
    });
    document.addEventListener("click", function (e) {
      if (
        menu.classList.contains("open") &&
        !menu.contains(e.target) &&
        !toggle.contains(e.target)
      )
        setNav(false);
    });
    var desktop = window.matchMedia("(min-width: 992px)");
    var onDesktop = function (e) {
      if (e.matches) setNav(false);
    };
    if (desktop.addEventListener) desktop.addEventListener("change", onDesktop);
    else if (desktop.addListener) desktop.addListener(onDesktop);
  }

  /* Reveal on scroll (staggered) */
  var revealEls = $$(".reveal");
  if ("IntersectionObserver" in window && !reduced) {
    var io = new IntersectionObserver(
      function (entries) {
        entries.forEach(function (e) {
          if (e.isIntersecting) {
            e.target.classList.add("in");
            io.unobserve(e.target);
          }
        });
      },
      { threshold: 0.12, rootMargin: "0px 0px -30px 0px" },
    );
    revealEls.forEach(function (el, i) {
      el.style.transitionDelay = (el.dataset.delay || (i % 6) * 60) + "ms";
      io.observe(el);
    });
  } else {
    revealEls.forEach(function (el) {
      el.classList.add("in");
    });
  }

  /* Animated counters */
  function fmt(el, v) {
    var d = parseInt(el.dataset.decimals || "0", 10);
    el.textContent =
      (el.dataset.prefix || "") +
      Number(v).toLocaleString(undefined, {
        minimumFractionDigits: d,
        maximumFractionDigits: d,
      }) +
      (el.dataset.suffix || "");
  }
  function runCounter(el) {
    var target = parseFloat(el.dataset.count || "0");
    if (reduced) {
      fmt(el, target);
      return;
    }
    var start = performance.now(),
      dur = 1500;
    (function step(now) {
      var p = Math.min(1, (now - start) / dur),
        e = 1 - Math.pow(1 - p, 3);
      fmt(el, target * e);
      if (p < 1) requestAnimationFrame(step);
    })(start);
  }
  var counters = $$("[data-count]");
  if ("IntersectionObserver" in window) {
    var cio = new IntersectionObserver(
      function (entries) {
        entries.forEach(function (e) {
          if (e.isIntersecting) {
            runCounter(e.target);
            cio.unobserve(e.target);
          }
        });
      },
      { threshold: 0.4 },
    );
    counters.forEach(function (el) {
      cio.observe(el);
    });
  } else {
    counters.forEach(runCounter);
  }

  /* Toasts */
  var stack = $("#toastStack");
  function toast(msg, type) {
    if (!stack || !msg) return;
    var t = document.createElement("div");
    t.className = "toast-item " + (type || "success");
    t.setAttribute("role", "status");
    var ico = document.createElement("span");
    ico.className = "toast-ico";
    ico.innerHTML = type === "error" ? "!" : "&#10003;";
    var body = document.createElement("div");
    body.textContent = msg;
    var x = document.createElement("button");
    x.className = "toast-x";
    x.type = "button";
    x.setAttribute("aria-label", "Dismiss");
    x.innerHTML = "&times;";
    x.addEventListener("click", kill);
    t.appendChild(ico);
    t.appendChild(body);
    t.appendChild(x);
    stack.appendChild(t);
    requestAnimationFrame(function () {
      requestAnimationFrame(function () {
        t.classList.add("show");
      });
    });
    var killed = false;
    function kill() {
      if (killed) return;
      killed = true;
      t.classList.remove("show");
      setTimeout(function () {
        t.remove();
      }, 400);
    }
    setTimeout(kill, 5200);
  }
  window.skyToast = toast;
  if (document.body.dataset.toastMessage)
    toast(document.body.dataset.toastMessage, "success");
  if (document.body.dataset.toastError)
    toast(document.body.dataset.toastError, "error");
  /* Hero parallax */
  var px = $("[data-parallax]");
  if (px && !reduced) {
    var ticking = false;
    window.addEventListener(
      "scroll",
      function () {
        if (ticking) return;
        ticking = true;
        requestAnimationFrame(function () {
          var y = window.scrollY;
          if (y < 1000)
            px.style.transform =
              "translate3d(0," + (y * 0.22).toFixed(1) + "px,0) scale(1.05)";
          ticking = false;
        });
      },
      { passive: true },
    );
  }

  /* Trip-type tabs (round trip vs one way) */
  function applyTripFields(trip) {
    $$("[data-trip-field]").forEach(function (f) {
      var field = f.getAttribute("data-trip-field");
      var on;
      if (field === "ReturnDate") on = trip === "roundtrip";
      else if (field === "RangeEndDate") on = trip === "oneway";
      else on = field === trip;
      f.style.display = on ? "" : "none";
      var input = f.querySelector("input, select");
      if (input) {
        input.disabled = !on;
        if (!on) input.value = "";
        input.required = on && field === "ReturnDate";
      }
    });
  }
  $$("[data-trip-toggle]").forEach(function (btn) {
    btn.addEventListener("click", function () {
      $$("[data-trip-toggle]").forEach(function (x) {
        x.classList.remove("active");
        x.setAttribute("aria-selected", "false");
      });
      btn.classList.add("active");
      btn.setAttribute("aria-selected", "true");
      var trip = btn.dataset.trip;
      var tripType = trip === "roundtrip" ? "RoundTrip" : "OneWay"; // date-range uses OneWay + RangeEndDate server-side
      var tt = document.querySelector("[name=TripType]");
      if (tt) tt.value = tripType;
      applyTripFields(trip);
    });
  });
  // Initialize date-field visibility/disabled/required states from the active tab.
  (function () {
    var tt = document.querySelector("[name=TripType]");
    var active = $$("[data-trip-toggle].active")[0];
    var cur =
      tt && tt.value === "RoundTrip"
        ? "roundtrip"
        : active
          ? active.dataset.trip
          : "oneway";
    applyTripFields(cur);
  })();

  /* Date fields: not in the past. Use a local calendar date (not UTC) so the value matches the user. */
  (function () {
    function localToday() {
      var d = new Date();
      return (
        d.getFullYear() +
        "-" +
        ("0" + (d.getMonth() + 1)).slice(-2) +
        "-" +
        ("0" + d.getDate()).slice(-2)
      );
    }
    $$("input[data-min-today]").forEach(function (i) {
      i.min = localToday();
    });
  })();

  /* Skeleton while searching */
  $$("form[data-skeleton]").forEach(function (f) {
    f.addEventListener("submit", function (e) {
      if (f.dataset.sent) return;
      if (!f.checkValidity()) return;
      e.preventDefault();
      var ov = $("#skeletonOverlay");
      if (ov && !reduced) {
        ov.classList.add("on");
        f.dataset.sent = "1";
        setTimeout(function () {
          f.submit();
        }, 850);
      } else {
        f.dataset.sent = "1";
        f.submit();
      }
    });
  });

  /* Flight results sorting */
  var list = $("#flightList");
  $$("[data-sort]").forEach(function (btn) {
    btn.addEventListener("click", function () {
      if (!list) return;
      $$("[data-sort]").forEach(function (x) {
        x.classList.remove("active");
        x.setAttribute("aria-pressed", "false");
      });
      btn.classList.add("active");
      btn.setAttribute("aria-pressed", "true");
      var k = btn.dataset.sort;
      var cards = $$(".flight-card", list);
      cards.sort(function (a, c) {
        if (k === "price")
          return parseFloat(a.dataset.price) - parseFloat(c.dataset.price);
        if (k === "duration")
          return (
            parseFloat(a.dataset.duration) - parseFloat(c.dataset.duration)
          );
        return a.dataset.dep.localeCompare(c.dataset.dep);
      });
      cards.forEach(function (c) {
        list.appendChild(c);
      });
      if (!reduced)
        cards.forEach(function (c, i) {
          c.classList.remove("in");
          c.style.transition = "none";
          void c.offsetHeight;
          c.style.transition = "";
          setTimeout(
            function () {
              c.classList.add("in");
            },
            40 + i * 55,
          );
        });
    });
  });

  /* Confirm modals */
  var pendingForm = null;
  function markSubmitting(form) {
    if (!form) return;
    form.dataset.submitting = "1";
    var btn = form.querySelector(
      'button[type="submit"]:not([disabled]), button:not([type])',
    );
    if (!btn) return;
    btn.dataset.originalText = btn.innerHTML;
    btn.classList.add("is-loading");
    btn.setAttribute("aria-busy", "true");
    btn.innerHTML =
      '<span class="btn-spinner" aria-hidden="true"></span><span>Processing…</span>';
    // Disable after the click completes so the button's own value is still posted.
    setTimeout(function () {
      btn.disabled = true;
    }, 0);
  }
  document.addEventListener("submit", function (e) {
    var f = e.target;
    if (!f || !f.matches || !f.matches("form")) return;
    if (f.matches("[data-skeleton]")) return; // search form owns its skeleton + guard
    if (f.matches("form[data-confirm]") && !f.dataset.confirmed) return; // confirm flow owns this submit
    if (f.dataset.submitting === "1") {
      e.preventDefault();
      return;
    }
    if (typeof f.checkValidity === "function" && !f.checkValidity()) return;
    markSubmitting(f);
  });
  document.addEventListener("submit", function (e) {
    var f = e.target;
    if (f.matches && f.matches("form[data-confirm]") && !f.dataset.confirmed) {
      e.preventDefault();
      pendingForm = f;
      var modalEl = document.getElementById("confirmModal");
      if (!modalEl || !window.bootstrap) {
        f.dataset.confirmed = "1";
        markSubmitting(f);
        f.submit();
        return;
      }
      var bodyEl = modalEl.querySelector(".modal-body");
      if (bodyEl)
        bodyEl.textContent =
          f.dataset.confirmMessage || "Are you sure you want to continue?";
      window.bootstrap.Modal.getOrCreateInstance(modalEl).show();
    }
  });
  var ok = $("#confirmOk");
  if (ok)
    ok.addEventListener("click", function () {
      if (pendingForm) {
        pendingForm.dataset.confirmed = "1";
        markSubmitting(pendingForm);
        pendingForm.submit();
      }
    });
  // Keyboard accessibility: focus the dialog action on open, close on Escape and
  // discard the pending form so it can never be submitted after dismissal.
  var confirmEl = document.getElementById("confirmModal");
  if (confirmEl && window.bootstrap) {
    confirmEl.addEventListener("shown.bs.modal", function () {
      var b = confirmEl.querySelector("#confirmOk");
      if (b) b.focus();
    });
    confirmEl.addEventListener("keydown", function (e) {
      if (e.key === "Escape") {
        e.preventDefault();
        pendingForm = null;
        window.bootstrap.Modal.getOrCreateInstance(confirmEl).hide();
      }
    });
  }
  // Restore buttons if the page is served from the back/forward cache.
  window.addEventListener("pageshow", function () {
    $$("form[data-submitting]").forEach(function (f) {
      delete f.dataset.submitting;
      var b = f.querySelector(".is-loading");
      if (!b) return;
      b.disabled = false;
      b.classList.remove("is-loading");
      b.removeAttribute("aria-busy");
      if (b.dataset.originalText) b.innerHTML = b.dataset.originalText;
    });
  });

  /* Admin table search + filter */
  var emptyAdminTables = {
    bookingsTable: "No bookings yet. Customer bookings will appear here.",
    promoTable: "No promo codes yet. Select Add Promo Code to create one.",
  };
  Object.keys(emptyAdminTables).forEach(function (id) {
    var table = document.getElementById(id);
    if (!table || table.querySelector("tbody tr")) return;
    var message = document.createElement("p");
    message.className = "admin-table-empty";
    message.textContent = emptyAdminTables[id];
    table.hidden = true;
    table.after(message);
  });

  $$("[data-table-filter]").forEach(function (inp) {
    var t = $(inp.dataset.tableFilter);
    if (!t) return;
    inp.addEventListener("input", function () {
      var q = inp.value.toLowerCase();
      $$("tbody tr", t).forEach(function (tr) {
        tr.style.display =
          tr.textContent.toLowerCase().indexOf(q) > -1 ? "" : "none";
      });
    });
  });
  $$("[data-table-select]").forEach(function (sel) {
    var t = $(sel.dataset.tableSelect);
    if (!t) return;
    sel.addEventListener("change", function () {
      var v = sel.value;
      $$("tbody tr", t).forEach(function (tr) {
        tr.style.display = v === "all" || tr.dataset.status === v ? "" : "none";
      });
    });
  });

  /* Reschedule option selection */
  $$(".alt-option input[type=radio]").forEach(function (r) {
    r.addEventListener("change", function () {
      $$(".alt-option").forEach(function (o) {
        o.classList.remove("selected");
      });
      r.closest(".alt-option").classList.add("selected");
      var s = $("#rescheduleSubmit");
      if (s) s.disabled = false;
    });
  });

  /* Admin sidebar (mobile) — aria state, Escape, focus trap, focus restore */
  var sidebar = $(".admin-sidebar"),
    mbtn = $("[data-admin-menu]"),
    scrim = $("#adminScrim");
  var sidebarFocusable = function () {
    if (!sidebar) return [];
    return $$(
      'a[href],button:not([disabled]),input:not([disabled]),select:not([disabled]),textarea:not([disabled]),[tabindex]:not([tabindex="-1"])',
      sidebar,
    ).filter(function (el) {
      return el.offsetParent !== null;
    });
  };
  function setSidebar(open, restoreFocus) {
    if (!sidebar) return;
    sidebar.classList.toggle("open", open);
    document.body.classList.toggle("admin-nav-open", open);
    if (scrim) {
      scrim.classList.toggle("on", open);
      scrim.setAttribute("aria-hidden", open ? "false" : "true");
    }
    if (mbtn) {
      mbtn.setAttribute("aria-expanded", open ? "true" : "false");
      mbtn.setAttribute(
        "aria-label",
        open ? "Close admin navigation" : "Open admin navigation",
      );
    }
    if (open) {
      document.addEventListener("keydown", sidebarKeydown);
      var first = sidebarFocusable()[0];
      if (first) first.focus();
    } else {
      document.removeEventListener("keydown", sidebarKeydown);
      if (restoreFocus && mbtn) mbtn.focus();
    }
  }
  function sidebarKeydown(e) {
    if (!sidebar || !sidebar.classList.contains("open")) return;
    if (e.key === "Escape") {
      e.preventDefault();
      setSidebar(false, true);
      return;
    }
    if (e.key !== "Tab") return;
    var items = sidebarFocusable();
    if (!items.length) return;
    var first = items[0],
      last = items[items.length - 1];
    if (e.shiftKey && document.activeElement === first) {
      e.preventDefault();
      last.focus();
    } else if (!e.shiftKey && document.activeElement === last) {
      e.preventDefault();
      first.focus();
    }
  }
  if (mbtn)
    mbtn.addEventListener("click", function () {
      setSidebar(!sidebar.classList.contains("open"));
    });
  if (scrim)
    scrim.addEventListener("click", function () {
      setSidebar(false, true);
    });
  $$(".admin-nav a").forEach(function (a) {
    a.addEventListener("click", function () {
      setSidebar(false);
    });
  });
  var adminDesktop = window.matchMedia("(min-width: 992px)");
  var onAdminDesktop = function (e) {
    if (e.matches) setSidebar(false);
  };
  if (adminDesktop.addEventListener)
    adminDesktop.addEventListener("change", onAdminDesktop);
  else if (adminDesktop.addListener) adminDesktop.addListener(onAdminDesktop);

  /* Remove literal fallback text from previously compiled Flight Status views. */
  $$(".status-route .pt > b + small").forEach(function (label) {
    label.textContent = label.textContent.replace(/\s*\?\? f\.(?:Origin|Destination)City\?\.CityName$/, "");
    label.hidden = !label.textContent.trim();
  });

  /* Cabin filter on search results */
  var cabinSel = $("[data-cabin-filter]");
  if (cabinSel)
    cabinSel.addEventListener("change", function () {
      var cabin = cabinSel.value;
      var list = $("#flightList");
      if (!list) return;
      $$(".flight-card", list).forEach(function (c) {
        c.style.display =
          cabin === "all" || c.dataset.cabin === cabin ? "" : "none";
      });
    });

  /* Animate chart bars when visible */
  var fills = $$(".hbar .fill");
  if ("IntersectionObserver" in window) {
    var fio = new IntersectionObserver(
      function (entries) {
        entries.forEach(function (e) {
          if (e.isIntersecting) {
            e.target.style.width = (e.target.dataset.width || 0) + "%";
            fio.unobserve(e.target);
          }
        });
      },
      { threshold: 0.3 },
    );
    fills.forEach(function (f) {
      fio.observe(f);
    });
  } else {
    fills.forEach(function (f) {
      f.style.width = (f.dataset.width || 0) + "%";
    });
  }
})();
