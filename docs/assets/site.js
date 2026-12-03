(function () {
  "use strict";

  // 1) Copy-to-clipboard buttons (SHA-256, Vodafone Cash, InstaPay)
  document.addEventListener("click", function (e) {
    var btn = e.target.closest("[data-copy]");
    if (!btn) return;
    var value = btn.getAttribute("data-copy");
    var doneLabel = btn.getAttribute("data-copied") || "Copied!";
    var origLabel = btn.getAttribute("data-orig") || btn.textContent;
    btn.setAttribute("data-orig", origLabel);

    function markCopied() {
      btn.textContent = doneLabel;
      clearTimeout(btn._copyTimer);
      btn._copyTimer = setTimeout(function () {
        btn.textContent = origLabel;
      }, 2000);
    }

    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(value).then(markCopied).catch(function () {
        fallbackCopy(value);
        markCopied();
      });
    } else {
      fallbackCopy(value);
      markCopied();
    }
  });

  function fallbackCopy(text) {
    var ta = document.createElement("textarea");
    ta.value = text;
    ta.style.position = "fixed";
    ta.style.opacity = "0";
    document.body.appendChild(ta);
    ta.select();
    try { document.execCommand("copy"); } catch (_) {}
    document.body.removeChild(ta);
  }

  // 2) Screenshot Lightbox Modal
  var lb = document.getElementById("ibogy-lightbox");
  var lbImg = document.getElementById("ibogy-lightbox-img");
  var lbCap = document.getElementById("ibogy-lightbox-cap");
  var lbClose = document.getElementById("ibogy-lightbox-close");

  if (lb && lbImg) {
    document.addEventListener("click", function (e) {
      var trigger = e.target.closest("[data-lightbox-src]");
      if (trigger) {
        lbImg.src = trigger.getAttribute("data-lightbox-src");
        lbImg.alt = trigger.getAttribute("data-lightbox-cap") || "";
        if (lbCap) lbCap.textContent = trigger.getAttribute("data-lightbox-cap") || "";
        lb.classList.add("open");
        lb.setAttribute("aria-hidden", "false");
        if (lbClose) lbClose.focus();
      } else if (e.target === lb || (lbClose && e.target.closest("#ibogy-lightbox-close"))) {
        closeLightbox();
      }
    });

    document.addEventListener("keydown", function (e) {
      if (e.key === "Escape" && lb.classList.contains("open")) {
        closeLightbox();
      }
    });
  }

  function closeLightbox() {
    if (!lb) return;
    lb.classList.remove("open");
    lb.setAttribute("aria-hidden", "true");
    if (lbImg) lbImg.src = "";
  }

  // 3) Instant Problem Finder Filter (Homepage EN & AR)
  var searchInput = document.getElementById("problem-search");
  if (searchInput) {
    var items = Array.prototype.slice.call(document.querySelectorAll(".finder-item"));
    var emptyMsg = document.getElementById("problem-empty");

    function normalize(s) {
      return (s || "")
        .toLowerCase()
        .replace(/[\u064B-\u065F\u0670]/g, "")
        .replace(/[أإآ]/g, "ا")
        .replace(/ى/g, "ي")
        .replace(/ة/g, "ه");
    }

    function applyFilter() {
      var q = normalize(searchInput.value.trim());
      var visible = 0;
      items.forEach(function (el) {
        var hay = normalize(el.getAttribute("data-tags") + " " + el.textContent);
        var match = !q || hay.indexOf(q) !== -1;
        el.classList.toggle("hidden", !match);
        if (match) visible++;
      });
      if (emptyMsg) {
        emptyMsg.style.display = visible === 0 ? "block" : "none";
      }
    }

    searchInput.addEventListener("input", applyFilter);

    document.addEventListener("click", function (e) {
      var chip = e.target.closest("[data-query]");
      if (!chip) return;
      searchInput.value = chip.getAttribute("data-query");
      applyFilter();
      searchInput.focus();
    });
  }
})();
