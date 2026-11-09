/* AI Farm - phone behaviour
   Adds: slide-in menu handling, a bottom navigation bar, the current page title in the
   top bar, keyboard-aware layout, and "table rows as cards" labels.
   It only drives the existing tab buttons, so it never duplicates any app logic. */
(function () {
  "use strict";

  const rail = document.getElementById("rail");
  const toggle = document.getElementById("mobile-nav-toggle");
  const titleEl = document.getElementById("mobile-page-title");
  const tabsEl = document.getElementById("tabs");
  if (!rail || !toggle || !tabsEl) return;

  const phoneQuery = window.matchMedia("(max-width: 900px)");

  /* ---------- menu drawer ---------- */
  const backdrop = document.createElement("div");
  backdrop.className = "nav-backdrop";
  backdrop.addEventListener("click", () => setDrawer(false));
  document.body.appendChild(backdrop);

  // The accessible name must contain the visible text (the page title), so keep them in step.
  function menuLabel(open) {
    const title = (titleEl && titleEl.textContent.trim()) || "AI Farm";
    return open ? `${title} - close menu` : `${title} - open menu`;
  }

  function setDrawer(open) {
    rail.classList.toggle("nav-open", open);
  }

  // The open menu covers the top bar, so give it its own close button.
  const closeButton = document.createElement("button");
  closeButton.type = "button";
  closeButton.className = "drawer-close";
  closeButton.setAttribute("aria-label", "Close menu");
  closeButton.textContent = "✕";
  closeButton.addEventListener("click", () => setDrawer(false));
  rail.insertBefore(closeButton, rail.firstChild);

  new MutationObserver(() => {
    const open = rail.classList.contains("nav-open");
    document.body.classList.toggle("nav-drawer-open", open && phoneQuery.matches);
    toggle.setAttribute("aria-expanded", String(open));
    toggle.setAttribute("aria-label", menuLabel(open));
    const icon = toggle.querySelector(".mobile-nav-toggle-icon");
    if (icon) icon.textContent = open ? "✕" : "☰";
  }).observe(rail, { attributes: true, attributeFilter: ["class"] });

  document.addEventListener("keydown", (event) => {
    if (event.key === "Escape") setDrawer(false);
  });
  phoneQuery.addEventListener("change", (event) => {
    if (!event.matches) setDrawer(false);
  });

  /* ---------- bottom navigation bar ---------- */
  const ITEMS = [
    { tab: "overview", icon: "◆", label: "Home" },
    { tab: "crops", icon: "✦", label: "Crops" },
    { tab: "livestock", icon: "◐", label: "Livestock" },
    { tab: "inventory", icon: "▣", label: "Stock" },
    { tab: "more", icon: "☰", label: "More" }
  ];

  const bottom = document.createElement("nav");
  bottom.className = "bottom-nav";
  bottom.setAttribute("aria-label", "Main");
  document.body.appendChild(bottom);
  document.body.classList.add("has-bottom-nav");

  const tabButton = (name) => tabsEl.querySelector(`.tab-btn[data-tab="${name}"]`);

  ITEMS.forEach((item) => {
    const button = document.createElement("button");
    button.type = "button";
    button.dataset.go = item.tab;
    button.innerHTML = `<span class="bn-ico" aria-hidden="true">${item.icon}</span><span class="bn-label">${item.label}</span>`;
    button.addEventListener("click", () => {
      if (item.tab === "more") {
        setDrawer(!rail.classList.contains("nav-open"));
        return;
      }
      const target = tabButton(item.tab);
      if (target) {
        target.click();
        window.scrollTo({ top: 0, behavior: "smooth" });
      }
    });
    bottom.appendChild(button);
  });

  function isShown(element) {
    return !!element && !element.hidden && getComputedStyle(element).display !== "none";
  }

  function syncNav() {
    const active = tabsEl.querySelector(".tab-btn.active");
    const activeName = active ? active.dataset.tab : "";

    // Some tabs are hidden for certain roles; hide the matching shortcut too.
    let primaryActive = false;
    bottom.querySelectorAll("button[data-go]").forEach((button) => {
      const name = button.dataset.go;
      if (name === "more") return;
      const visible = isShown(tabButton(name));
      button.hidden = !visible;
      const isActive = visible && name === activeName;
      button.classList.toggle("active", isActive);
      if (isActive) primaryActive = true;
    });
    // When the current page isn't one of the shortcuts, highlight "More".
    const more = bottom.querySelector('button[data-go="more"]');
    if (more) more.classList.toggle("active", !primaryActive);

    if (titleEl && active) {
      const label = active.querySelector("span:last-of-type:not(.tab-badge)") || active;
      titleEl.textContent = label.textContent.trim() || "AI Farm";
      if (!rail.classList.contains("nav-open")) toggle.setAttribute("aria-label", menuLabel(false));
    }
  }

  new MutationObserver(syncNav).observe(tabsEl, {
    subtree: true,
    attributes: true,
    attributeFilter: ["class", "hidden", "style"]
  });
  syncNav();
  window.addEventListener("load", () => setTimeout(syncNav, 400));

  /* ---------- keep the bottom bar out of the way of the keyboard ---------- */
  const isField = (el) => el && el.matches && el.matches("input:not([type=checkbox]):not([type=radio]):not([type=button]):not([type=submit]),select,textarea");
  document.addEventListener("focusin", (event) => {
    if (isField(event.target)) document.body.classList.add("kbd-open");
  });
  document.addEventListener("focusout", () => {
    setTimeout(() => {
      if (!isField(document.activeElement)) document.body.classList.remove("kbd-open");
    }, 120);
  });

  /* ---------- tables: put each column's name on its cells ---------- */
  function labelTables() {
    document.querySelectorAll("table").forEach((table) => {
      const heads = [...table.querySelectorAll("thead th")].map((th) => th.textContent.trim());
      if (!heads.length) return;
      table.classList.add("stack");
      table.querySelectorAll("tbody tr").forEach((row) => {
        [...row.children].forEach((cell, index) => {
          if (cell.tagName !== "TD" || cell.hasAttribute("colspan")) return;
          const label = heads[index] || "";
          if (cell.dataset.label !== label) cell.dataset.label = label;
        });
      });
    });
  }

  let pending = false;
  new MutationObserver(() => {
    if (pending) return;
    pending = true;
    requestAnimationFrame(() => {
      pending = false;
      labelTables();
    });
  }).observe(document.body, { childList: true, subtree: true });
  labelTables();
})();
