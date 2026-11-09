/* ============================================================
   Backend integration.

   Backend integration:
     - Session / sign out
     - Farm, Users, Reports and Shifts
     - Crop Lifecycle, Livestock, Inventory and Tasks
     - Greenhouses and Growing Zones
   The operations modules below load from and save to SQL Server through the
   ASP.NET Core API. The existing render functions are reused so the UI stays
   consistent while the browser arrays act only as a view cache.
   ============================================================ */

const API_BASE_URL = window.AI_FARM_API_BASE
    || (window.location.protocol === "file:" ? "https://localhost:5226" : window.location.origin);

// Keep all frontend API traffic in one place. If the backend port changes,
// update this value only.
const API_ORIGIN = API_BASE_URL.replace(/\/$/, "");


/* ---------- authenticated fetch ---------- */

async function authFetch(path, options = {}) {
    // The sign-in token is an HttpOnly cookie, so the browser sends it by itself.
    const response = await fetch(`${API_ORIGIN}${path}`, {
        ...options,
        credentials: "same-origin",
        headers: {
            "Content-Type": "application/json",
            "X-AIFarm-Request": "1",
            ...(options.headers || {})
        }
    });

    if (response.status === 401) {
        // Token missing, expired, or rejected - there's no refresh-token
        // flow built, so the only correct move is to sign the person out
        // cleanly rather than show a dashboard that can't load anything.
        localStorage.clear();
        sessionStorage.clear();
        window.location.replace("./auth.html");
        throw new Error("Session expired");
    }

    return response;
}

async function readJson(response) {
    try { return await response.json(); } catch { return {}; }
}

/* Buttons and dropdowns inside tables are drawn by other scripts after each load, so they are
   switched on or off here whenever the page content changes. */
const ACTION_PERMISSIONS = {
    "data-remove-variety": "crops.manage", "data-remove-planting": "crops.manage", "data-remove-treatment": "crops.manage",
    "data-remove-obs": "crops.manage", "data-remove-harvest": "crops.manage", "data-advance-stage": "crops.manage",
    "data-remove-livestock": "livestock.manage", "data-remove-livestock-health": "livestock.manage", "data-remove-breeding": "livestock.manage",
    "data-remove-vax": "livestock.manage", "data-remove-livestock-log": "livestock.manage", "data-remove-production": "livestock.manage",
    "data-remove-stock": "inventory.manage", "data-remove-supplier": "inventory.manage", "data-remove-po": "inventory.manage",
    "data-qty-delta": "inventory.manage", "data-po-status": "inventory.manage",
    "data-remove-task": "tasks.manage", "data-task-status": "tasks.updateStatus", "data-quick-complete": "tasks.updateStatus",
    "data-remove-field": "fields.manage", "data-remove-asset": "assets.manage", "data-asset-status": "assets.manage"
};

function applyActionGating() {
    Object.entries(ACTION_PERMISSIONS).forEach(([attribute, permission]) => {
        const allowed = hasPerm(permission);
        document.querySelectorAll("[" + attribute + "]").forEach(el => {
            if (el.tagName === "SELECT" || el.tagName === "INPUT") el.disabled = !allowed;
            else el.style.display = allowed ? "" : "none";
        });
    });
}

function startActionGating() {
    applyActionGating();
    let timer = null;
    new MutationObserver(() => {
        clearTimeout(timer);
        timer = setTimeout(applyActionGating, 50);
    }).observe(document.body, { childList: true, subtree: true });
}

/* ---------- permissions (what this person may do RIGHT NOW) ----------
   The server decides on every request. The screens only mirror it: they ask GET /api/Auth/me
   every few seconds, so when the Owner changes a role the buttons appear or disappear within
   moments (the page refreshes itself once when something changed). */

function permissionStore() {
    return localStorage.getItem("token") ? localStorage : sessionStorage;
}

function currentPermissions() {
    try { return JSON.parse(permissionStore().getItem("permissions") || "[]"); } catch { return []; }
}

function hasPerm(name) {
    return currentPermissions().includes(name);
}

async function syncPermissions() {
    try {
        const response = await authFetch("/api/Auth/me");
        if (!response.ok) return;
        const me = await readJson(response);
        const store = permissionStore();
        const before = store.getItem("permissions");
        const after = JSON.stringify(me.permissions || []);
        const roleChanged = !!me.role && me.role !== store.getItem("role");
        if (me.role) store.setItem("role", me.role);
        store.setItem("permissions", after);
        if (before !== after || roleChanged) {
            showToast("Your access was updated. Refreshing...", "success");
            setTimeout(() => window.location.reload(), 1200);
        }
    } catch (error) {
        /* offline or signed out: authFetch already handles sign-out; nothing else to do */
    }
}

function startPermissionSync() {
    syncPermissions();
    setInterval(() => { if (!document.hidden) syncPermissions(); }, 15000);
    document.addEventListener("visibilitychange", () => { if (!document.hidden) syncPermissions(); });
}

function explainConnectionError(error, action = "complete this action") {
    console.error(`${action} failed:`, error);
    if (window.location.protocol === "file:") {
        return `Open https://localhost:5226/auth.html first, then use the dashboard from there.`;
    }
    if (error?.name === "TypeError" || error?.message?.toLowerCase().includes("failed to fetch")) {
        return `Secure API connection failed at ${API_ORIGIN}. Run TRUST-HTTPS-CERTIFICATE.ps1 and make sure the backend is running.`;
    }
    return `Couldn’t ${action}: ${error?.message || "unknown error"}`;
}


/* ---------- toast notifications ----------
   Replaces alert() for the errors/success messages scattered through Users,
   Reports and Shifts below. A blocking browser alert() stops the whole page
   until dismissed and looks nothing like the rest of the dashboard; this
   just drops a small card into the corner and lets it fade on its own. */

function showToast(message, kind = "error") {
    const stack = document.getElementById("toast-stack");
    if (!stack) { console.log(`[toast:${kind}]`, message); return; }

    const toast = document.createElement("div");
    toast.className = `toast ${kind}`;
    toast.textContent = message;
    stack.appendChild(toast);

    setTimeout(() => {
        toast.classList.add("fade-out");
        toast.addEventListener("animationend", () => toast.remove());
    }, 4500);
}


/* ---------- session / sign out ---------- */

function renderSessionStatus() {
    const statusEl = document.getElementById("user-status");
    const textEl = document.getElementById("user-status-text");

    const storage = localStorage.getItem("token") ? localStorage : sessionStorage;
    const username = storage.getItem("username");
    const role = storage.getItem("role");

    if (username) {
        statusEl.classList.add("signed-in");
        textEl.textContent = `${username} · ${role || ""}`;
    }
}

document.getElementById("logout-btn").addEventListener("click", async () => {
    // Ask the server to clear the sign-in cookie; sign out here even if that call fails.
    try { await fetch(`${API_ORIGIN}/api/Auth/logout`, { method: "POST", credentials: "same-origin", headers: { "X-AIFarm-Request": "1" } }); } catch { /* offline: still sign out locally */ }
    localStorage.clear();
    sessionStorage.clear();
    window.location.replace("./auth.html");
});


/* ---------- farm (read-only) ---------- */

async function loadFarm() {
    try {
        const response = await authFetch("/api/Farm/my-farm");
        const data = await readJson(response);

        if (!response.ok) {
            console.error("Could not load farm:", data.message || response.status);
            return;
        }

        FARMS.length = 0;
        FARMS.push({
            id: String(data.id),
            name: data.farmName,
            location: data.farmLocation,
            size: `${data.farmArea} ${data.areaUnit}`,
            type: data.farmType,
            area: data.farmArea,
            areaUnit: data.areaUnit,
            primaryCrop: data.primaryCrop,
            ownerId: data.ownerId
        });

        renderFarmSelect();
        renderFarmsTable();
        renderOverviewStats();

        // Only ever one farm per account right now - the select exists for
        // when/if that changes, but there's nothing to choose between yet.
        const farmSelect = document.getElementById("farm-select");
        if (farmSelect) farmSelect.disabled = true;

        // Show the actual farm name prominently, right under the product
        // brand at the top of the sidebar - not just tucked into the
        // select. This is the answer to "which farm am I in?"
        const brandSub = document.querySelector(".brand-sub");
        if (brandSub) brandSub.textContent = data.farmName;

        const settingsFarm = document.getElementById("settings-farm");
        if (settingsFarm) settingsFarm.textContent = `${data.farmName} — ${data.farmLocation}`;

    } catch (error) {
        if (error.message !== "Session expired") {
            console.error("Farm request failed:", error);
        }
    }
}


/* ---------- settings: account details ---------- */

function renderAccountSettings() {
    const nameEl = document.getElementById("settings-name");
    const emailEl = document.getElementById("settings-email");
    const roleEl = document.getElementById("settings-role");
    if (!nameEl) return;

    const storage = localStorage.getItem("token") ? localStorage : sessionStorage;
    nameEl.textContent = storage.getItem("username") || "—";
    emailEl.textContent = storage.getItem("email") || "—";
    roleEl.textContent = storage.getItem("role") || "—";
    // settings-farm is filled in by loadFarm() once the farm request returns
    initEmailSettings(storage.getItem("role"));
}

/* ---------- settings: email (Outlook) check, Owner only ---------- */

async function initEmailSettings(role) {
    const card = document.getElementById("email-settings-card");
    if (!card) return;
    card.hidden = !hasPerm("roles.permissions.manage");
    if (!hasPerm("roles.permissions.manage")) return;

    const statusText = document.getElementById("email-status-text");
    const button = document.getElementById("email-test-btn");
    const result = document.getElementById("email-test-result");

    try {
        const response = await authFetch("/api/Email/status");
        const data = await readJson(response);
        if (!response.ok) throw new Error(data.message || "Could not read the email setup.");
        statusText.textContent = data.configured
            ? `Email is set up (provider: ${data.provider}). Send yourself a test to confirm it reaches Outlook.`
            : `Email is not set up yet (provider: ${data.provider}). Follow EMAIL-OUTLOOK-SETUP.md, restart the API, then test here.`;
    } catch (error) {
        if (error.message !== "Session expired") statusText.textContent = error.message;
    }

    if (button && !button.dataset.bound) {
        button.dataset.bound = "1";
        button.addEventListener("click", async () => {
            button.disabled = true;
            result.textContent = "Sending…";
            try {
                const response = await authFetch("/api/Email/test", { method: "POST" });
                const data = await readJson(response);
                result.textContent = data.message || (response.ok ? "Test email sent." : "The test email failed.");
            } catch (error) {
                if (error.message !== "Session expired") result.textContent = error.message || "The test email failed.";
            } finally {
                button.disabled = false;
            }
        });
    }
}


/* ---------- settings: change password (PUT /api/Auth/change-password) ---------- */

function initChangePassword() {
    const form = document.getElementById("change-password-form");
    if (!form) return;

    const banner = document.getElementById("password-banner");

    function showPasswordBanner(message, kind) {
        banner.textContent = message;
        banner.className = `hint visible ${kind}`;
    }

    form.addEventListener("submit", async (event) => {
        event.preventDefault();

        const currentPassword = document.getElementById("current-password").value;
        const newPassword = document.getElementById("new-password").value;
        const confirmNewPassword = document.getElementById("confirm-new-password").value;

        if (newPassword !== confirmNewPassword) {
            showPasswordBanner("New passwords do not match.", "error");
            return;
        }

        const submitButton = form.querySelector("button[type=submit]");
        submitButton.disabled = true;

        try {
            const response = await authFetch("/api/Auth/change-password", {
                method: "PUT",
                body: JSON.stringify({ currentPassword, newPassword, confirmNewPassword })
            });

            const data = await readJson(response);

            if (!response.ok) {
                showPasswordBanner(data.message || "Could not update password.", "error");
                return;
            }

            form.reset();
            showPasswordBanner(data.message || "Password updated.", "success");

        } catch (error) {
            if (error.message !== "Session expired") {
                console.error("Change password request failed:", error);
                showPasswordBanner("Couldn't reach the server.", "error");
            }
        } finally {
            submitButton.disabled = false;
        }
    });
}


/* ---------- settings: preferences (local only, not sent anywhere) ---------- */

function initPreferences() {
    const compactToggle = document.getElementById("pref-compact-tables");
    const lowStockToggle = document.getElementById("pref-low-stock-alerts");
    if (!compactToggle) return;

    compactToggle.checked = localStorage.getItem("pref-compact-tables") === "true";
    document.body.classList.toggle("compact-tables", compactToggle.checked);

    lowStockToggle.checked = localStorage.getItem("pref-low-stock-alerts") !== "false"; // default on

    compactToggle.addEventListener("change", () => {
        localStorage.setItem("pref-compact-tables", String(compactToggle.checked));
        document.body.classList.toggle("compact-tables", compactToggle.checked);
    });

    lowStockToggle.addEventListener("change", () => {
        localStorage.setItem("pref-low-stock-alerts", String(lowStockToggle.checked));
        renderOverviewStats();
    });
}


/* ---------- team / users ---------- */

function mapUserToTeamRow(u) {
    return {
        id: u.id,
        name: u.name,
        email: u.email,
        role: u.role,
        isActive: u.isActive,
        status: u.isActive ? "Active" : "Inactive"
    };
}

async function loadTeam() {
    const role = localStorage.getItem("role") || sessionStorage.getItem("role");
    const canManageUsers = hasPerm("users.view");

    if (!canManageUsers) {
        // Worker/Agronomist/Technician accounts don't have the users.view
        // permission - the backend would return 403 for this request. No
        // point making it and confusing the console; show why instead.
        const tbody = document.querySelector("#team-table tbody");
        tbody.innerHTML = `<tr><td colspan="5" style="color:var(--text-muted);">Your role cannot view or manage users.</td></tr>`;
        document.getElementById("team-form").style.display = "none";
        renderOverviewSnapshot();
        return;
    }

    try {
        const response = await authFetch("/api/User");
        const data = await readJson(response);

        if (!response.ok) {
            console.error("Could not load users:", data.message || response.status);
            return;
        }

        TEAM.length = 0;
        data.forEach(u => TEAM.push(mapUserToTeamRow(u)));

        renderTeamTable();
        renderOverviewStats();
        renderOverviewSnapshot();

    } catch (error) {
        if (error.message !== "Session expired") {
            console.error("User list request failed:", error);
        }
    }
}

function assignableRolesForCurrentUser() {
    const role = localStorage.getItem("role") || sessionStorage.getItem("role");
    return role === "Owner"
        ? ["Manager", "Worker", "Agronomist", "Technician"]
        : role === "Manager"
            ? ["Worker", "Agronomist", "Technician"]
            : [];
}

function renderTeamRoleOptions() {
    const select = document.getElementById("team-role");
    if (!select) return;
    const roles = assignableRolesForCurrentUser();
    select.innerHTML = `<option value="">Select role</option>` +
        roles.map(role => `<option value="${role}">${role}</option>`).join("");
}

function initTeamForm() {
    renderTeamRoleOptions();

    const searchInput = document.getElementById("team-search");
    if (searchInput) {
        searchInput.addEventListener("input", () => {
            TEAM_SEARCH = searchInput.value.trim();
            renderTeamTable();
        });
    }

    document.getElementById("team-form").addEventListener("submit", async (event) => {
        event.preventDefault();

        const fullName = document.getElementById("team-name").value.trim();
        const email = document.getElementById("team-email").value.trim();
        const mobile = document.getElementById("team-mobile").value.trim();
        const role = document.getElementById("team-role").value;
        const password = document.getElementById("team-password").value;

        if (!role) {
            showToast("Select a role for the new user.");
            return;
        }

        try {
            const response = await authFetch("/api/User", {
                method: "POST",
                body: JSON.stringify({
                    fullName, email, mobile, role,
                    password, confirmPassword: password
                })
            });

            const data = await readJson(response);

            if (!response.ok) {
                const validationText = data.errors ? Object.values(data.errors).flat().join(" ") : null;
                showToast(data.message || validationText || "Could not add user.");
                return;
            }

            document.getElementById("team-form").reset();
            await loadTeam();
            showToast("User added.", "success");

        } catch (error) {
            if (error.message !== "Session expired") {
                console.error("Create user request failed:", error);
                showToast(explainConnectionError(error, "add the user"));
            }
        }
    });
}

function initTeamRowActions() {
    document.getElementById("team-table").addEventListener("change", async (event) => {
        const select = event.target.closest("[data-role-select]");
        if (!select) return;

        const userId = select.dataset.id;
        const previousRole = select.dataset.currentRole;
        const newRole = select.value;

        try {
            const response = await authFetch(`/api/User/${userId}/role`, {
                method: "PUT",
                body: JSON.stringify({ role: newRole })
            });

            const data = await readJson(response);

            if (!response.ok) {
                showToast(data.message || "Could not update role.");
                select.value = previousRole; // revert the dropdown
                return;
            }

            await loadTeam();
            showToast("Role updated.", "success");

        } catch (error) {
            if (error.message !== "Session expired") {
                console.error("Role update failed:", error);
                select.value = previousRole;
            }
        }
    });

    document.getElementById("team-table").addEventListener("click", async (event) => {
        const button = event.target.closest("[data-toggle-status]");
        if (!button) return;

        const userId = button.dataset.id;
        const isCurrentlyActive = button.dataset.active === "true";

        try {
            const response = await authFetch(`/api/User/${userId}/status`, {
                method: "PUT",
                body: JSON.stringify({ isActive: !isCurrentlyActive })
            });

            const data = await readJson(response);

            if (!response.ok) {
                showToast(data.message || "Could not update status.");
                return;
            }

            await loadTeam();
            showToast("Status updated.", "success");

        } catch (error) {
            if (error.message !== "Session expired") {
                console.error("Status update failed:", error);
            }
        }
    });
}


/* ---------- farm structure: greenhouses & zones ---------- */

let GREENHOUSES = [];
let ZONES = [];

function canManageFarmStructure() {
    return hasPerm("zones.create") || hasPerm("greenhouses.create") || hasPerm("farms.create");
}

function renderGreenhouses() {
    const tbody = document.querySelector("#greenhouse-table tbody");
    const zoneSelect = document.getElementById("zone-greenhouse");
    if (!tbody) return;

    if (!GREENHOUSES.length) {
        tbody.innerHTML = `<tr><td colspan="6" class="empty-row">No greenhouses have been added yet.</td></tr>`;
    } else {
        tbody.innerHTML = GREENHOUSES.map(g => `
            <tr>
                <td>${escapeHtml(g.greenhouseName)}</td>
                <td>${escapeHtml(g.greenhouseType)}</td>
                <td>${escapeHtml(g.area)} ${escapeHtml(g.areaUnit || "m²")}</td>
                <td>${escapeHtml(g.location)}</td>
                <td>${g.zoneCount ?? ZONES.filter(z => z.greenhouseId === g.id).length}</td>
                <td><span class="badge role">${escapeHtml(g.status || "Active")}</span></td>
            </tr>
        `).join("");
    }

    if (zoneSelect) {
        zoneSelect.innerHTML = `<option value="">Select greenhouse</option>` + GREENHOUSES.map(g =>
            `<option value="${g.id}">${escapeHtml(g.greenhouseName)}</option>`
        ).join("");
    }
}

function renderZones() {
    const tbody = document.querySelector("#zone-table tbody");
    if (!tbody) return;

    if (!ZONES.length) {
        tbody.innerHTML = `<tr><td colspan="7" class="empty-row">No zones have been added yet.</td></tr>`;
        return;
    }

    tbody.innerHTML = ZONES.map(z => {
        const greenhouse = GREENHOUSES.find(g => g.id === z.greenhouseId);
        return `
            <tr>
                <td>${escapeHtml(z.zoneName)}</td>
                <td>${escapeHtml(z.zoneType || "—")}</td>
                <td>${escapeHtml(z.area)} ${escapeHtml(z.areaUnit || "m²")}</td>
                <td>${escapeHtml(greenhouse?.greenhouseName || "Standalone")}</td>
                <td><span class="badge role">${escapeHtml(z.status || "active")}</span></td>
                <td>${z.id}</td>
                <td>${canManageFarmStructure() ? (z.greenhouseId ? `<button type="button" class="mini-btn" data-disconnect-zone="${z.id}">Disconnect</button>` : `<select data-connect-zone="${z.id}"><option value="">Connect to greenhouse</option>${GREENHOUSES.map(g => `<option value="${g.id}">${escapeHtml(g.greenhouseName)}</option>`).join("")}</select> <button type="button" class="mini-btn" data-connect-zone-submit="${z.id}">Connect</button>`) : "—"}</td>
            </tr>
        `;
    }).join("");
}

async function loadFarmStructure() {
    try {
        const [greenhouseResponse, zoneResponse] = await Promise.all([
            authFetch("/api/Greenhouse"),
            authFetch("/api/Zone")
        ]);

        const greenhouseData = await readJson(greenhouseResponse);
        const zoneData = await readJson(zoneResponse);

        if (!greenhouseResponse.ok) {
            throw new Error(greenhouseData.message || `Greenhouse request failed (${greenhouseResponse.status})`);
        }
        if (!zoneResponse.ok) {
            throw new Error(zoneData.message || `Zone request failed (${zoneResponse.status})`);
        }

        GREENHOUSES = Array.isArray(greenhouseData) ? greenhouseData : [];
        ZONES = Array.isArray(zoneData) ? zoneData : [];
        renderGreenhouses();
        renderZones();

        const manage = canManageFarmStructure();
        const greenhouseForm = document.getElementById("greenhouse-form");
        const zoneForm = document.getElementById("zone-form");
        if (greenhouseForm) greenhouseForm.style.display = manage ? "" : "none";
        if (zoneForm) zoneForm.style.display = manage ? "" : "none";

    } catch (error) {
        if (error.message !== "Session expired") {
            console.error("Farm structure request failed:", error);
            const tbody = document.querySelector("#greenhouse-table tbody");
            if (tbody) tbody.innerHTML = `<tr><td colspan="6" class="empty-row">Could not load farm structure. ${escapeHtml(error.message)}</td></tr>`;
        }
    }
}

function initFarmStructureForms() {
    const greenhouseForm = document.getElementById("greenhouse-form");
    const zoneForm = document.getElementById("zone-form");
    if (!greenhouseForm || !zoneForm) return;

    greenhouseForm.addEventListener("submit", async event => {
        event.preventDefault();
        const button = greenhouseForm.querySelector("button[type=submit]");
        button.disabled = true;
        try {
            const response = await authFetch("/api/Greenhouse", {
                method: "POST",
                body: JSON.stringify({
                    greenhouseName: document.getElementById("greenhouse-name").value.trim(),
                    greenhouseType: document.getElementById("greenhouse-type").value.trim(),
                    area: Number(document.getElementById("greenhouse-area").value),
                    location: document.getElementById("greenhouse-location").value.trim(),
                    farmId: Number(localStorage.getItem("farmId") || sessionStorage.getItem("farmId") || 0)
                })
            });
            const data = await readJson(response);
            if (!response.ok) {
                showToast(data.message || `Could not create greenhouse (${response.status}).`);
                return;
            }
            greenhouseForm.reset();
            showToast(data.message || "Greenhouse created successfully.", "success");
            await loadFarmStructure();
        } catch (error) {
            if (error.message !== "Session expired") showToast(explainConnectionError(error, "create the greenhouse"));
        } finally { button.disabled = false; }
    });

    zoneForm.addEventListener("submit", async event => {
        event.preventDefault();
        const button = zoneForm.querySelector("button[type=submit]");
        button.disabled = true;
        try {
            const response = await authFetch("/api/Zone", {
                method: "POST",
                body: JSON.stringify({
                    zoneName: document.getElementById("zone-name").value.trim(),
                    zoneType: document.getElementById("zone-type").value.trim(),
                    area: Number(document.getElementById("zone-area").value),
                    areaUnit: "m²",
                    status: "active",
                    greenhouseId: document.getElementById("zone-greenhouse").value ? Number(document.getElementById("zone-greenhouse").value) : null
                })
            });
            const data = await readJson(response);
            if (!response.ok) {
                showToast(data.message || `Could not create zone (${response.status}).`);
                return;
            }
            zoneForm.reset();
            showToast(data.message || "Zone created successfully.", "success");
            await loadFarmStructure();
        } catch (error) {
            if (error.message !== "Session expired") showToast(explainConnectionError(error, "create the zone"));
        } finally { button.disabled = false; }
    });
}

document.addEventListener("click", async event => {
    const disconnectButton = event.target.closest("[data-disconnect-zone]");
    const connectButton = event.target.closest("[data-connect-zone-submit]");
    const zoneId = disconnectButton?.dataset.disconnectZone || connectButton?.dataset.connectZoneSubmit;
    if (!zoneId) return;

    const zone = ZONES.find(z => String(z.id) === String(zoneId));
    if (!zone) return;

    let greenhouseId = null;
    if (connectButton) {
        const select = document.querySelector(`[data-connect-zone="${zoneId}"]`);
        greenhouseId = select?.value ? Number(select.value) : null;
        if (!greenhouseId) {
            showToast("Select a greenhouse first.");
            return;
        }
    }

    const button = disconnectButton || connectButton;
    button.disabled = true;
    try {
        const response = await authFetch(`/api/Zone/${zoneId}`, {
            method: "PUT",
            body: JSON.stringify({
                zoneName: zone.zoneName,
                zoneType: zone.zoneType || "",
                area: Number(zone.area),
                areaUnit: zone.areaUnit || "m²",
                status: zone.status || "active",
                greenhouseId
            })
        });
        const data = await readJson(response);
        if (!response.ok) {
            showToast(data.message || `Could not update zone (${response.status}).`);
            return;
        }
        showToast(greenhouseId ? "Zone connected to greenhouse." : "Zone disconnected from greenhouse.", "success");
        await loadFarmStructure();
    } catch (error) {
        if (error.message !== "Session expired") showToast(explainConnectionError(error, "update the zone"));
    } finally {
        button.disabled = false;
    }
});

/* ---------- shift clock in/out ----------
   The backend has fully implemented this (Step 5: POST
   /api/shifts/clock-in, /clock-out, GET /api/shifts/current) but nothing in
   the dashboard used it before now. Available to every role - everyone who
   logs work needs a shift, not just field staff. */

let currentShiftState = { isClockedIn: false, clockInUtc: null };

function renderShiftWidget() {
    const dot = document.getElementById("shift-dot");
    const text = document.getElementById("shift-status-text");
    const button = document.getElementById("shift-clock-btn");

    button.disabled = false;

    if (currentShiftState.isClockedIn) {
        dot.classList.add("on");
        const since = new Date(currentShiftState.clockInUtc).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
        text.textContent = `Clocked in since ${since}`;
        button.textContent = "Clock Out";
        button.classList.add("is-clocked-in");
    } else {
        dot.classList.remove("on");
        text.textContent = "Not clocked in";
        button.textContent = "Clock In";
        button.classList.remove("is-clocked-in");
    }
}

async function loadShiftStatus() {
    try {
        const response = await authFetch("/api/Shifts/current");
        const data = await readJson(response);

        if (!response.ok) {
            console.error("Could not load shift status:", data.message || response.status);
            return;
        }

        currentShiftState = { isClockedIn: data.isClockedIn, clockInUtc: data.clockInUtc };
        renderShiftWidget();

    } catch (error) {
        if (error.message !== "Session expired") {
            console.error("Shift status request failed:", error);
        }
    }
}

document.getElementById("shift-clock-btn").addEventListener("click", async () => {
    const button = document.getElementById("shift-clock-btn");
    const endpoint = currentShiftState.isClockedIn ? "/api/Shifts/clock-out" : "/api/Shifts/clock-in";

    button.disabled = true;

    try {
        const response = await authFetch(endpoint, { method: "POST", body: JSON.stringify({}) });
        const data = await readJson(response);

        if (!response.ok) {
            showToast(data.message || "Could not update your shift.");
            button.disabled = false;
            return;
        }

        await loadShiftStatus();

    } catch (error) {
        if (error.message !== "Session expired") {
            console.error("Clock in/out request failed:", error);
            button.disabled = false;
        }
    }
});


/* ---------- role / permission management ----------
   The authorization layer already reads RolePermissions into JWT claims.
   This UI is the missing management layer: Owner can inspect the matrix and
   replace the permission set for a non-Owner role. The API remains the final
   authority; hiding this card is only a convenience. */

let RBAC_ROLES = [];
let RBAC_PERMISSIONS = [];
let RBAC_SELECTED_ROLE = null;

function permissionGroupName(permissionName) {
    const resource = String(permissionName || "").split(".")[0] || "other";
    return resource.charAt(0).toUpperCase() + resource.slice(1);
}

function renderRolePermissionEditor() {
    const select = document.getElementById("permission-role-select");
    const editor = document.getElementById("role-permissions-editor");
    const list = document.getElementById("role-permissions-list");
    const status = document.getElementById("role-permissions-status");
    if (!select || !editor || !list) return;

    if (!RBAC_SELECTED_ROLE) {
        editor.hidden = true;
        return;
    }

    editor.hidden = false;
    status.textContent = RBAC_SELECTED_ROLE.name === "Owner"
        ? "Owner always has full access."
        : `${RBAC_SELECTED_ROLE.permissions.length} permission(s) currently assigned.`;

    if (RBAC_SELECTED_ROLE.name === "Owner") {
        list.innerHTML = `<div class="card"><p class="hint">The Owner role is protected and always receives every permission.</p></div>`;
        document.getElementById("save-role-permissions-btn").disabled = true;
        return;
    }

    document.getElementById("save-role-permissions-btn").disabled = false;

    const selected = new Set(RBAC_SELECTED_ROLE.permissions);
    const groups = {};
    RBAC_PERMISSIONS.forEach(permission => {
        const group = permissionGroupName(permission.name);
        (groups[group] ||= []).push(permission);
    });

    list.innerHTML = Object.entries(groups).map(([group, permissions]) => `
        <div class="permission-group">
            <h3>${escapeHtml(group)}</h3>
            ${permissions.map(permission => `
                <label class="permission-item">
                    <input type="checkbox" data-rbac-permission="${escapeHtml(permission.name)}" ${selected.has(permission.name) ? "checked" : ""}>
                    <span>
                        <span class="permission-name">${escapeHtml(permission.name)}</span>
                        ${permission.description ? `<span class="permission-description">${escapeHtml(permission.description)}</span>` : ""}
                    </span>
                </label>
            `).join("")}
        </div>
    `).join("");
}

async function loadRolePermissions() {
    const card = document.getElementById("role-permissions-card");
    if (!card) return;

    if (!hasPerm("roles.permissions.manage")) {
        card.hidden = true;
        return;
    }

    card.hidden = false;
    try {
        const [rolesResponse, permissionsResponse] = await Promise.all([
            authFetch("/api/Roles"),
            authFetch("/api/Roles/permissions")
        ]);
        const rolesData = await readJson(rolesResponse);
        const permissionsData = await readJson(permissionsResponse);

        if (!rolesResponse.ok) throw new Error(rolesData.message || `Could not load roles (${rolesResponse.status}).`);
        if (!permissionsResponse.ok) throw new Error(permissionsData.message || `Could not load permissions (${permissionsResponse.status}).`);

        RBAC_ROLES = rolesData;
        RBAC_PERMISSIONS = permissionsData;

        const select = document.getElementById("permission-role-select");
        select.innerHTML = `<option value="">Select role</option>` + RBAC_ROLES.map(role =>
            `<option value="${role.id}">${escapeHtml(role.name)}</option>`
        ).join("");

        RBAC_SELECTED_ROLE = null;
        renderRolePermissionEditor();
    } catch (error) {
        if (error.message !== "Session expired") {
            card.hidden = true;
            showToast(explainConnectionError(error, "load role permissions"));
        }
    }
}

function initRolePermissionManagement() {
    const select = document.getElementById("permission-role-select");
    const loadButton = document.getElementById("load-role-permissions-btn");
    const saveButton = document.getElementById("save-role-permissions-btn");
    if (!select || !loadButton || !saveButton) return;

    select.addEventListener("change", () => {
        RBAC_SELECTED_ROLE = RBAC_ROLES.find(role => String(role.id) === String(select.value)) || null;
        renderRolePermissionEditor();
    });

    loadButton.addEventListener("click", () => {
        RBAC_SELECTED_ROLE = RBAC_ROLES.find(role => String(role.id) === String(select.value)) || null;
        renderRolePermissionEditor();
    });

    saveButton.addEventListener("click", async () => {
        if (!RBAC_SELECTED_ROLE || RBAC_SELECTED_ROLE.name === "Owner") return;

        const permissions = [...document.querySelectorAll("[data-rbac-permission]:checked")]
            .map(input => input.getAttribute("data-rbac-permission"));

        saveButton.disabled = true;
        try {
            const response = await authFetch(`/api/Roles/${RBAC_SELECTED_ROLE.id}/permissions`, {
                method: "PUT",
                body: JSON.stringify({ permissions })
            });
            const data = await readJson(response);

            if (!response.ok) {
                showToast(data.message || `Could not update permissions (${response.status}).`);
                return;
            }

            RBAC_SELECTED_ROLE.permissions = data.permissions || permissions;
            renderRolePermissionEditor();
            showToast(`${data.message || "Permissions updated."} The change applies to those users within a few seconds.`, "success");
        } catch (error) {
            if (error.message !== "Session expired") showToast(explainConnectionError(error, "update role permissions"));
        } finally {
            saveButton.disabled = false;
        }
    });
}

/* ---------- field reports (real backend data) ----------
   Workers/Technicians submit a report. Manager/Owner/Agronomist see every
   report on the farm and can attach a recommendation. Owner/Manager approve
   it. This is now enforced by ReportsController on the backend, not just by
   what this file chooses to render - a Worker who edited this file directly
   still can't reach another user's reports, because GET /api/reports
   requires the reports.view permission Worker accounts don't have. */

let FIELD_REPORTS = [];

function currentUserRole() {
    return localStorage.getItem("role") || sessionStorage.getItem("role") || "";
}

function currentUserName() {
    return localStorage.getItem("username") || sessionStorage.getItem("username") || "Unknown user";
}

function canReviewReports() {
    return hasPerm("reports.view");
}

function canApproveReports() {
    return hasPerm("reports.approve");
}

function canExportFarmPdfs() {
    return hasPerm("reports.export");
}


/* ---------- role gating on the local-demo tabs ----------
   Fields, Assets, Crop Lifecycle, Livestock, Inventory and Tasks have no
   backend yet (see docs/DASHBOARD-CONNECTION.md), so there is nothing for a
   permission policy to enforce server-side the way Reports, Users, Zones
   and Farm are enforced. This is UI-only: it hides "add" forms from roles
   that shouldn't normally use them, matching the same hierarchy as the
   connected tabs, but a Worker who edits this file directly and re-submits
   the form would still succeed, because there's no ReportsController-style
   backend check behind it. Real enforcement for these tabs would mean
   building the same permission-policy pattern used for Reports - worth
   doing before this goes near real users, not before then.

   Agronomist gets the crop-specific forms (variety/planting/treatment) in
   addition to view access, since crop decisions are their job. Everything
   else structural (fields, assets, livestock, purchase orders, tasks) is
   Owner/Manager only, same as Zones and Users already are for real. */

const DEMO_TAB_FORM_RULES = {
    "field-form": "fields.manage",
    "asset-form": "assets.manage",
    "variety-form": "crops.manage",
    "planting-form": "crops.manage",
    "crop-event-form": "crops.record",
    "treatment-form": "crops.record",
    "health-obs-form": "crops.record",
    "harvest-form": "crops.record",
    "livestock-form": "livestock.manage",
    "livestock-health-form": "livestock.record",
    "livestock-event-form": "livestock.manage",
    "breeding-form": "livestock.manage",
    "vax-form": "livestock.manage",
    "livestock-log-form": "livestock.record",
    "production-form": "livestock.record",
    "stock-form": "inventory.manage",
    "stock-usage-form": "inventory.use",
    "inventory-movement-form": "inventory.manage",
    "supplier-form": "inventory.manage",
    "po-form": "inventory.manage",
    "purchase-receive-form": "inventory.manage",
    "cost-form": "inventory.manage",
    "full-task-form": "tasks.manage"
};

/* Hide the form (and say why) when the person lacks the permission. The form is kept in the page,
   only hidden, so it can reappear if the Owner grants the permission. */
function applyDemoTabRoleGating() {
    Object.entries(DEMO_TAB_FORM_RULES).forEach(([formId, permission]) => {
        const form = document.getElementById(formId);
        if (!form) return;

        let notice = form.nextElementSibling;
        if (!notice || !notice.hasAttribute("data-permission-notice")) {
            notice = document.createElement("p");
            notice.className = "hint";
            notice.style.marginTop = "0.6rem";
            notice.setAttribute("data-permission-notice", "");
            form.insertAdjacentElement("afterend", notice);
        }

        const allowed = hasPerm(permission);
        form.style.display = allowed ? "" : "none";
        notice.style.display = allowed ? "none" : "";
        notice.textContent = "View only for your role. Ask the Owner for the permission \"" + permission + "\" if you need to add records here.";
    });
}

async function loadFieldReports() {
    const isReviewer = canReviewReports();
    const endpoint = isReviewer ? "/api/Reports" : "/api/Reports/mine";

    try {
        const response = await authFetch(endpoint);
        const data = await readJson(response);

        if (!response.ok) {
            console.error("Could not load reports:", data.message || response.status);
            return;
        }

        FIELD_REPORTS = data;
        renderFieldReports();
        renderOverviewSnapshot();

    } catch (error) {
        if (error.message !== "Session expired") {
            console.error("Reports request failed:", error);
        }
    }
}

let reportsSearchTerm = "";

function renderFieldReports() {
    const tbody = document.querySelector("#field-reports-table tbody");
    const hint = document.getElementById("field-reports-hint");
    const form = document.getElementById("field-report-form");

    const isReviewer = canReviewReports();
    const username = (localStorage.getItem("username") || sessionStorage.getItem("username"));

    // Workers/Technicians only see their own submissions; reviewers see all.
    let visible = isReviewer
        ? FIELD_REPORTS
        : FIELD_REPORTS.filter(r => r.submittedBy === username);

    if (reportsSearchTerm) {
        const q = reportsSearchTerm.toLowerCase();
        visible = visible.filter(r =>
            r.submittedBy.toLowerCase().includes(q) ||
            r.category.toLowerCase().includes(q) ||
            r.summary.toLowerCase().includes(q) ||
            r.status.toLowerCase().includes(q)
        );
    }

    hint.textContent = isReviewer
        ? "Showing every report submitted across the farm"
        : "Showing only the reports you've submitted";

    form.style.display = isReviewer ? "none" : "flex";

    // Nav badge: reviewers see reports with no recommendation yet, OR a
    // rejected one waiting on a fresh recommendation (their job either
    // way); approvers see reports pending their decision. "How many of
    // these need me, right now" - always computed off the FULL set, not
    // the filtered/searched view, so the badge doesn't change just because
    // someone typed in the search box.
    const badge = document.getElementById("reports-badge");
    let actionable = 0;
    if (canApproveReports()) {
        actionable = FIELD_REPORTS.filter(r => r.status === "Pending approval").length;
    } else if (canReviewReports()) {
        actionable = FIELD_REPORTS.filter(r => !r.recommendation || r.status === "Rejected").length;
    }
    if (badge) {
        badge.textContent = actionable;
        badge.style.display = actionable > 0 ? "inline-flex" : "none";
    }

    if (!visible.length) {
        tbody.innerHTML = `<tr><td colspan="5" style="color:var(--text-muted);">${reportsSearchTerm ? "No reports match your search." : "No reports yet."}</td></tr>`;
        return;
    }

    tbody.innerHTML = visible.slice().reverse().map(r => {
        const statusBadge = r.status === "Approved"
            ? `<span class="badge status-approved">Approved</span>`
            : r.status === "Rejected"
                ? `<span class="badge status-rejected">Rejected</span>`
                : r.status === "Pending approval"
                    ? `<span class="badge status-pending">Pending approval</span>`
                    : `<span class="badge status-none">No recommendation yet</span>`;

        // A rejected report still shows its (rejected) recommendation text
        // as a record of what was turned down, but a reviewer needs to be
        // able to submit a fresh one - same as if there were none at all.
        const needsRecommendation = !r.recommendation || r.status === "Rejected";

        let actionCell = "";
        if (isReviewer && needsRecommendation) {
            actionCell = `<button type="button" class="chip-x" data-add-recommendation data-id="${r.id}" title="Add recommendation">+ Recommend</button>`;
        } else if (canApproveReports() && r.status === "Pending approval") {
            actionCell = `
                <button type="button" class="chip-x" data-approve-report data-id="${r.id}" title="Approve">✓ Approve</button>
                <button type="button" class="chip-x" data-reject-report data-id="${r.id}" title="Reject" style="margin-left:0.3rem;">✗ Reject</button>
            `;
        }

        return `
            <tr data-id="${r.id}">
                <td>${escapeHtml(r.submittedBy)} <span class="badge role" style="margin-left:4px;">${escapeHtml(r.submittedByRole)}</span></td>
                <td>[${escapeHtml(r.category)}] ${escapeHtml(r.summary)}</td>
                <td>${escapeHtml(r.recommendation || "—")}</td>
                <td>${statusBadge}</td>
                <td>${actionCell}</td>
            </tr>
        `;
    }).join("");
}

function initFieldReports() {
    document.getElementById("field-report-form").addEventListener("submit", async (event) => {
        event.preventDefault();

        const category = document.getElementById("field-report-category").value;
        const summary = document.getElementById("field-report-summary").value.trim();
        if (!summary) return;

        const submitButton = event.target.querySelector("button[type=submit]");
        submitButton.disabled = true;

        try {
            const response = await authFetch("/api/Reports", {
                method: "POST",
                body: JSON.stringify({ category, summary })
            });
            const data = await readJson(response);

            if (!response.ok) {
                showToast(data.message || "Could not submit the report.");
                return;
            }

            event.target.reset();
            await loadFieldReports();
            showToast("Report submitted.", "success");

        } catch (error) {
            if (error.message !== "Session expired") {
                console.error("Report submission failed:", error);
                showToast(explainConnectionError(error, "submit the report"));
            }
        } finally {
            submitButton.disabled = false;
        }
    });

    document.getElementById("field-reports-table").addEventListener("click", async (event) => {
        const recommendBtn = event.target.closest("[data-add-recommendation]");
        if (recommendBtn) {
            const text = prompt("Recommendation for this report:");
            if (!text || !text.trim()) return;

            try {
                const response = await authFetch(`/api/Reports/${recommendBtn.dataset.id}/recommendation`, {
                    method: "POST",
                    body: JSON.stringify({ text: text.trim() })
                });
                const data = await readJson(response);

                if (!response.ok) {
                    showToast(data.message || "Could not add the recommendation.");
                    return;
                }

                await loadFieldReports();
                showToast("Recommendation added.", "success");

            } catch (error) {
                if (error.message !== "Session expired") {
                    console.error("Add recommendation failed:", error);
                }
            }
            return;
        }

        const approveBtn = event.target.closest("[data-approve-report]");
        if (approveBtn) {
            try {
                const response = await authFetch(`/api/Reports/${approveBtn.dataset.id}/approve`, {
                    method: "PUT",
                    body: JSON.stringify({})
                });
                const data = await readJson(response);

                if (!response.ok) {
                    showToast(data.message || "Could not approve the report.");
                    return;
                }

                await loadFieldReports();
                showToast("Report approved.", "success");

            } catch (error) {
                if (error.message !== "Session expired") {
                    console.error("Approve report failed:", error);
                }
            }
            return;
        }

        const rejectBtn = event.target.closest("[data-reject-report]");
        if (rejectBtn) {
            try {
                const response = await authFetch(`/api/Reports/${rejectBtn.dataset.id}/reject`, {
                    method: "PUT",
                    body: JSON.stringify({})
                });
                const data = await readJson(response);

                if (!response.ok) {
                    showToast(data.message || "Could not reject the report.");
                    return;
                }

                await loadFieldReports();
                showToast("Report rejected - it's back with the reviewer for a fresh recommendation.", "success");

            } catch (error) {
                if (error.message !== "Session expired") {
                    console.error("Reject report failed:", error);
                }
            }
        }
    });

    const searchInput = document.getElementById("reports-search");
    if (searchInput) {
        searchInput.addEventListener("input", () => {
            reportsSearchTerm = searchInput.value.trim();
            renderFieldReports();
        });
    }
}


/* ---------- shift / attendance report (real backend data) ---------- */

function formatShiftTime(iso) {
    if (!iso) return "—";
    return new Date(iso).toLocaleString([], { month: "short", day: "numeric", hour: "2-digit", minute: "2-digit" });
}

let TEAM_SHIFTS = [];
let MY_SHIFTS = [];

async function loadShiftReport() {
    const canViewTeam = hasPerm("shifts.viewTeam");

    try {
        const myResponse = await authFetch("/api/Shifts/history");
        const myShifts = await readJson(myResponse);

        if (!myResponse.ok) {
            console.error("Could not load shift history:", myShifts.message || myResponse.status);
            return;
        }

        MY_SHIFTS = myShifts;

        const myTbody = document.querySelector("#my-shifts-table tbody");
        myTbody.innerHTML = myShifts.length
            ? myShifts.map(s => `
                <tr>
                    <td>${formatShiftTime(s.clockInUtc)}</td>
                    <td>${s.isOpen ? "Still clocked in" : formatShiftTime(s.clockOutUtc)}</td>
                    <td>${s.isOpen ? "—" : Math.round((new Date(s.clockOutUtc) - new Date(s.clockInUtc)) / 36e5 * 100) / 100}</td>
                </tr>
              `).join("")
            : `<tr><td colspan="3" style="color:var(--text-muted);">No shifts recorded yet.</td></tr>`;

        let statsSource = myShifts;

        if (canViewTeam) {
            const teamResponse = await authFetch("/api/Shifts/team");
            const teamShifts = await readJson(teamResponse);

            if (teamResponse.ok) {
                document.getElementById("team-shifts-section").style.display = "";
                const teamTbody = document.querySelector("#team-shifts-table tbody");
                teamTbody.innerHTML = teamShifts.length
                    ? teamShifts.map(s => `
                        <tr>
                            <td>${s.userName}</td>
                            <td>${formatShiftTime(s.clockInUtc)}</td>
                            <td>${s.isOpen ? "Still clocked in" : formatShiftTime(s.clockOutUtc)}</td>
                            <td>${s.hoursWorked ?? "—"}</td>
                        </tr>
                      `).join("")
                    : `<tr><td colspan="4" style="color:var(--text-muted);">No shifts recorded yet.</td></tr>`;

                statsSource = teamShifts.map(s => ({
                    clockInUtc: s.clockInUtc, clockOutUtc: s.clockOutUtc, isOpen: s.isOpen
                }));

                TEAM_SHIFTS = teamShifts;
            }
        }

        // Calculations: total hours across the relevant shift set, how many
        // are currently open, and the total count on record.
        const totalHours = statsSource.reduce((sum, s) => {
            if (s.isOpen || !s.clockOutUtc) return sum;
            return sum + (new Date(s.clockOutUtc) - new Date(s.clockInUtc)) / 36e5;
        }, 0);

        document.getElementById("shift-stat-total-hours").textContent = Math.round(totalHours * 100) / 100;
        document.getElementById("shift-stat-open-count").textContent = statsSource.filter(s => s.isOpen).length;
        document.getElementById("shift-stat-shift-count").textContent = statsSource.length;

        renderOverviewSnapshot();

    } catch (error) {
        if (error.message !== "Session expired") {
            console.error("Shift report request failed:", error);
        }
    }
}


/* ---------- CSV export for the shift/attendance tables ----------
   Pure client-side - the data is already loaded (MY_SHIFTS / TEAM_SHIFTS),
   so this just reshapes it and triggers a browser download. No backend
   endpoint needed for this one. */

function downloadCsv(filename, rows) {
    const csv = rows.map(row =>
        row.map(cell => {
            const value = String(cell ?? "");
            // Quote any cell containing a comma, quote, or newline, and
            // escape internal quotes by doubling them - standard CSV rules.
            return /[",\n]/.test(value) ? `"${value.replace(/"/g, '""')}"` : value;
        }).join(",")
    ).join("\r\n");

    const blob = new Blob([csv], { type: "text/csv;charset=utf-8;" });
    const url = URL.createObjectURL(blob);

    const link = document.createElement("a");
    link.href = url;
    link.download = filename;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
}

function hoursBetween(clockInUtc, clockOutUtc) {
    if (!clockOutUtc) return "";
    return Math.round((new Date(clockOutUtc) - new Date(clockInUtc)) / 36e5 * 100) / 100;
}

function initShiftExports() {
    const myBtn = document.getElementById("export-my-shifts-csv");
    const teamBtn = document.getElementById("export-team-shifts-csv");

    if (myBtn) {
        myBtn.addEventListener("click", () => {
            if (!MY_SHIFTS.length) {
                showToast("No shifts to export yet.");
                return;
            }
            const rows = [["Clock in", "Clock out", "Hours"]];
            MY_SHIFTS.forEach(s => rows.push([
                s.clockInUtc, s.isOpen ? "Still clocked in" : s.clockOutUtc,
                s.isOpen ? "" : hoursBetween(s.clockInUtc, s.clockOutUtc)
            ]));
            downloadCsv(`my-shifts-${new Date().toISOString().slice(0, 10)}.csv`, rows);
            showToast("CSV downloaded.", "success");
        });
    }

    if (teamBtn) {
        teamBtn.addEventListener("click", () => {
            if (!TEAM_SHIFTS.length) {
                showToast("No shifts to export yet.");
                return;
            }
            const rows = [["User", "Clock in", "Clock out", "Hours"]];
            TEAM_SHIFTS.forEach(s => rows.push([
                s.userName, s.clockInUtc, s.isOpen ? "Still clocked in" : s.clockOutUtc,
                s.isOpen ? "" : (s.hoursWorked ?? hoursBetween(s.clockInUtc, s.clockOutUtc))
            ]));
            downloadCsv(`team-shifts-${new Date().toISOString().slice(0, 10)}.csv`, rows);
            showToast("CSV downloaded.", "success");
        });
    }
}


/* ---------- overview snapshot (real, calculated, role-adaptive) ----------
   Reuses TEAM, TEAM_SHIFTS, FIELD_REPORTS and currentShiftState - all
   already fetched by the functions above - rather than making its own
   requests. Called after each of those finishes loading, so whichever
   arrives last is the one that leaves the snapshot correct. */

function renderOverviewSnapshot() {
    const grid = document.getElementById("snapshot-grid");
    const role = currentUserRole();
    const cards = [];

    // Same fix as renderFieldReports()'s badge count: a Rejected report
    // still has recommendation text sitting on it (kept as a record of what
    // was turned down), so "no recommendation" alone would miss it. This
    // was inconsistent with the Reports tab's own badge until now - both
    // read off the same definition.
    const needsRecommendation = r => !r.recommendation || r.status === "Rejected";

    if (hasPerm("reports.approve")) {
        const clockedInNow = TEAM_SHIFTS.filter(s => s.isOpen).length;
        const pendingApprovals = FIELD_REPORTS.filter(r => r.status === "Pending approval").length;
        const awaitingRecommendation = FIELD_REPORTS.filter(needsRecommendation).length;

        cards.push(
            { label: "Team members", value: TEAM.length, sub: `${TEAM.filter(t => t.isActive).length} active`, cls: "" },
            { label: "Clocked in now", value: clockedInNow, sub: "across the whole farm", cls: "" },
            { label: "Reports awaiting recommendation", value: awaitingRecommendation, sub: "no recommendation yet", cls: awaitingRecommendation ? "warn" : "" },
            { label: "Pending your approval", value: pendingApprovals, sub: "recommended, not yet approved", cls: pendingApprovals ? "warn" : "" }
        );
    } else if (hasPerm("reports.view")) {
        const awaitingRecommendation = FIELD_REPORTS.filter(needsRecommendation).length;

        cards.push(
            { label: "Reports to review", value: FIELD_REPORTS.length, sub: "visible to your role", cls: "" },
            { label: "Awaiting your recommendation", value: awaitingRecommendation, sub: "no recommendation added yet", cls: awaitingRecommendation ? "warn" : "" },
            { label: "Your shift", value: currentShiftState.isClockedIn ? "Clocked in" : "Clocked out", sub: currentShiftState.isClockedIn ? "since " + new Date(currentShiftState.clockInUtc).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" }) : "", cls: "" }
        );
    } else {
        // Worker / Technician
        const approved = FIELD_REPORTS.filter(r => r.status === "Approved").length;

        cards.push(
            { label: "Reports you've submitted", value: FIELD_REPORTS.length, sub: `${approved} approved`, cls: "" },
            { label: "Your shift", value: currentShiftState.isClockedIn ? "Clocked in" : "Clocked out", sub: currentShiftState.isClockedIn ? "since " + new Date(currentShiftState.clockInUtc).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" }) : "", cls: currentShiftState.isClockedIn ? "" : "warn" }
        );
    }

    grid.innerHTML = cards.map(c => `
        <div class="stat-card ${c.cls}">
            <div class="stat-label">${escapeHtml(c.label)}</div>
            <div class="stat-value">${escapeHtml(c.value)}</div>
            <div class="stat-sub">${escapeHtml(c.sub)}</div>
        </div>
    `).join("");

    renderNeedsAttentionList(role, needsRecommendation);
}


/* ---------- "Needs your attention" - a visible list, not just a count ----------
   The snapshot cards above tell a reviewer/approver *how many* reports need
   them; this shows *which ones*, right on Overview, without a click into
   Reports first. Worker/Technician don't get this - they're not reviewing
   anything, just submitting. */

function renderNeedsAttentionList(role, needsRecommendation) {
    const card = document.getElementById("needs-attention-card");
    const list = document.getElementById("needs-attention-list");
    if (!card || !list) return;

    const isApprover = hasPerm("reports.approve");
    const isReviewer = hasPerm("reports.view") || isApprover;

    if (!isReviewer) {
        card.style.display = "none";
        return;
    }

    let items = [];
    if (isApprover) {
        items = FIELD_REPORTS
            .filter(r => r.status === "Pending approval")
            .map(r => ({ ...r, actionLabel: "Approve or reject" }));
    }
    items = items.concat(
        FIELD_REPORTS
            .filter(needsRecommendation)
            .map(r => ({ ...r, actionLabel: "Add recommendation" }))
    );

    if (!items.length) {
        card.style.display = "none";
        return;
    }

    card.style.display = "";
    list.innerHTML = items.slice(0, 5).map(r => `
        <li>
            <span>[${escapeHtml(r.category)}] ${escapeHtml(r.summary)}</span>
            <span class="hint">${escapeHtml(r.submittedBy)} · ${escapeHtml(r.actionLabel)}</span>
        </li>
    `).join("");
}


/* ---------- boot ---------- */

document.addEventListener("DOMContentLoaded", () => {
    startPermissionSync();
    startActionGating();
    renderSessionStatus();
    renderAccountSettings();
    initChangePassword();
    initPreferences();
    applyDemoTabRoleGating();
    loadFarm();
    loadFarmStructure();
    loadTeam();
    loadShiftStatus();
    loadShiftReport();
    initTeamForm();
    initTeamRowActions();
    initFarmStructureForms();
    initFieldReports();
    loadFieldReports();
    initShiftExports();
});

/* ============================================================
   REAL OPERATIONS MODULES
   Crop Lifecycle, Livestock, Inventory and Tasks are now persisted through
   the backend. The existing arrays are only a browser-side view cache.
   ============================================================ */

function opDate(value){ return value ? String(value).slice(0,10) : ""; }
function opTime(value){
    if (!value) return "";
    const d = new Date(value);
    return Number.isNaN(d.getTime()) ? String(value) : d.toLocaleString([], {month:"short",day:"numeric",hour:"2-digit",minute:"2-digit"});
}
function replaceArray(target, rows){ target.splice(0, target.length, ...(Array.isArray(rows) ? rows : [])); }
async function opRequest(path, options = {}) {
    const response = await authFetch(`/api/Operations${path}`, options);
    const data = await readJson(response);
    if (!response.ok) throw new Error(data.message || data.title || `Request failed (${response.status})`);
    return data;
}
async function opPost(path, body){
    return opRequest(path, {method:"POST", body:JSON.stringify(body)});
}
async function opDelete(path){ return opRequest(path, {method:"DELETE"}); }
async function opPut(path, body){ return opRequest(path, {method:"PUT", body:JSON.stringify(body)}); }

function renderBreedingLog(){
    const el = document.getElementById("breeding-log");
    if (!el) return;
    if (!BREEDING.length){ el.innerHTML = `<li><span style="color:var(--text-muted);">No breeding records yet.</span></li>`; return; }
    el.innerHTML = BREEDING.map(x => `
        <li data-id="${x.id}">
            <span><strong>${escapeHtml(x.batch)}</strong> — ${escapeHtml(x.event)}${x.notes ? ` — ${escapeHtml(x.notes)}` : ""}</span>
            <span class="log-time">${escapeHtml(x.date)} <button class="chip-x" data-remove-breeding title="Remove">×</button></span>
        </li>`).join("");
}
function renderTaskHistory(){
    const el=document.getElementById("task-history");
    if(!el) return;
    if(!TASK_HISTORY.length){ el.innerHTML=`<li><span style="color:var(--text-muted);">No task history yet.</span></li>`; return; }
    el.innerHTML=TASK_HISTORY.slice(0,30).map(h=>`<li><span>${escapeHtml(h.action)} — status: ${escapeHtml(h.status)} <span style="color:var(--text-muted);">— ${escapeHtml(h.changedBy)}</span></span><span class="log-time">${opTime(h.createdAt)}</span></li>`).join("");
}

function renderUsageLog(){
    const el = document.getElementById("stock-usage-log");
    if (!el) return;
    if (!INVENTORY_USAGE.length){ el.innerHTML = `<li><span style="color:var(--text-muted);">No stock usage recorded yet.</span></li>`; return; }
    el.innerHTML = INVENTORY_USAGE.slice(0,20).map(x => `
        <li data-id="${x.id}">
            <span><strong>${escapeHtml(x.item)}</strong> — ${escapeHtml(x.quantity)} ${escapeHtml(x.unit)} used for ${escapeHtml(x.usedFor)} <span style="color:var(--text-muted);">— ${escapeHtml(x.who)}</span></span>
            <span class="log-time">${opTime(x.createdAt)}</span>
        </li>`).join("");
}

let INVENTORY_USAGE = [];
let INVENTORY_SUMMARY = [];

function renderInventorySummary(){
    const tbody = document.querySelector("#inventory-summary-table tbody");
    if (!tbody) return;
    if (!INVENTORY_SUMMARY.length){ tbody.innerHTML = `<tr><td colspan="8" style="color:var(--text-muted);">No inventory transactions or items recorded yet.</td></tr>`; return; }
    tbody.innerHTML = INVENTORY_SUMMARY.map(x => {
        const variance = Number(x.variance || 0);
        const varianceLabel = Math.abs(variance) < 0.000001 ? "0" : variance.toFixed(2);
        const status = x.needsReorder ? `<span class="badge warn">Reorder</span>` : `<span class="badge ok">OK</span>`;
        return `<tr><td><strong>${escapeHtml(x.item)}</strong><br><span class="hint">${escapeHtml(x.category || "")} · ${escapeHtml(x.unit || "")}</span></td><td>${Number(x.startingQuantity || 0)} ${escapeHtml(x.unit || "")}</td><td>${Number(x.additions || 0)} ${escapeHtml(x.unit || "")}</td><td>${Number(x.deductions || 0)} ${escapeHtml(x.unit || "")}</td><td>${Number(x.losses || 0)} ${escapeHtml(x.unit || "")}</td><td><strong>${Number(x.currentQuantity || 0)} ${escapeHtml(x.unit || "")}</strong></td><td>${varianceLabel}</td><td>${status}</td></tr>`;
    }).join("");
}

function renderOperationsSummary(){
    const el=document.getElementById("operations-summary-grid"); if(!el) return;
    const cropInitial=PLANTING.reduce((sum,p)=>sum+(Number(p.initialCount)||0),0);
    const cropCurrent=PLANTING.filter(p=>p.lifecycleStatus!=="Archived").reduce((sum,p)=>sum+(Number(p.currentCount)||0),0);
    const cropLosses=CROP_TRANSACTIONS.filter(t=>t.action==="Loss"&&!t.isReversed).reduce((sum,t)=>sum+(Number(t.quantity)||0),0);
    const cropHarvested=CROP_TRANSACTIONS.filter(t=>t.action==="Harvest"&&!t.isReversed).reduce((sum,t)=>sum+(Number(t.quantity)||0),0);
    const livestockInitial=LIVESTOCK.reduce((sum,x)=>sum+(Number(x.initialCount)||0),0);
    const livestockCurrent=LIVESTOCK.filter(x=>x.lifecycleStatus!=="Archived").reduce((sum,x)=>sum+(Number(x.currentCount)||0),0);
    const livestockBirths=LIVESTOCK_TRANSACTIONS.filter(t=>t.action==="Birth"&&!t.isReversed).reduce((sum,t)=>sum+(Number(t.quantity)||0),0);
    const livestockDeductions=LIVESTOCK_TRANSACTIONS.filter(t=>["Mortality","Sale","Transfer"].includes(t.action)&&!t.isReversed).reduce((sum,t)=>sum+(Number(t.quantity)||0),0);
    const lowStock=INVENTORY_SUMMARY.filter(x=>x.needsReorder).length;
    const stockIn=INVENTORY_SUMMARY.reduce((sum,x)=>sum+(Number(x.additions)||0),0);
    const stockOut=INVENTORY_SUMMARY.reduce((sum,x)=>sum+(Number(x.deductions)||0),0);
    const stockWaste=INVENTORY_SUMMARY.reduce((sum,x)=>sum+(Number(x.losses)||0),0);
    const cards=[
      {title:"Crops",items:[["Initial plants",cropInitial],["Plants lost",cropLosses],["Plants harvested",cropHarvested],["Current plants",cropCurrent]]},
      {title:"Livestock",items:[["Starting animals",livestockInitial],["Births",livestockBirths],["Losses / sales / transfers",livestockDeductions],["Current animals",livestockCurrent]]},
      {title:"Inventory",items:[["Stock in",stockIn.toFixed(2)],["Stock used / out",stockOut.toFixed(2)],["Stock wasted / lost",stockWaste.toFixed(2)],["Items to reorder",lowStock],["Tracked items",INVENTORY_SUMMARY.length]]}
    ];
    el.innerHTML=cards.map(card=>`<article class="data-flow-card"><h3>${escapeHtml(card.title)}</h3>${card.items.map(([label,value])=>`<div class="data-flow-row"><span>${label}</span><strong>${value}</strong></div>`).join("")}</article>`).join("");
}

function populatePurchaseReceiveSelect(){
    const select=document.getElementById("receive-purchase"); if(!select) return;
    const current=select.value;
    const pending=PO_LOG.filter(p=>p.status!=="Received");
    select.innerHTML=`<option value="">Select an unreceived purchase</option>`+pending.map(p=>`<option value="${p.id}">${escapeHtml(p.type)} — ${escapeHtml(p.text)} (${escapeHtml(p.status||"Pending")})</option>`).join("");
    if(pending.some(p=>String(p.id)===String(current))) select.value=current;
}

async function loadCropOperations(){
    try {
        const data = await opRequest("/crops");
        replaceArray(CROP_VARIETIES, (data.varieties||[]).map(x=>({id:x.id,crop:x.crop,variety:x.variety,notes:x.notes,createdAt:x.createdAt})));
        replaceArray(PLANTING, (data.plantings||[]).map(x=>({id:x.id,crop:x.crop,field:x.field,planted:opDate(x.planted),harvest:opDate(x.expectedHarvest),stage:x.stage,status:x.status,initialCount:x.initialCount,currentCount:x.currentCount,lifecycleStatus:x.lifecycleStatus||"Active",harvestedCount:x.harvestedCount||0,harvestStatus:x.harvestStatus||""})));
        replaceArray(CROP_TRANSACTIONS, (data.transactions||[]).map(x=>({...x,date:opDate(x.occurredAt)})));
        replaceArray(TREATMENTS, (data.activities||[]).map(x=>({id:x.id,crop:x.crop,type:x.type,text:x.text,who:x.who,date:opDate(x.eventDate)||opDate(x.createdAt),time:opTime(x.createdAt)})));
        replaceArray(HEALTH_OBS, (data.observations||[]).map(x=>({id:x.id,crop:x.crop,field:x.field,text:x.text,severity:x.severity,who:x.who,date:opDate(x.eventDate)||opDate(x.createdAt),time:opTime(x.createdAt)})));
        replaceArray(HARVESTS, (data.harvests||[]).map(x=>({id:x.id,crop:x.crop,field:x.field,date:opDate(x.date),qty:x.quantity,unit:x.unit})));
        renderVarietyTable(); renderStageBoard(); renderPlantingTable(); renderOperationSelectors(); renderOperationTransactionLog("crop-transaction-log",CROP_TRANSACTIONS);
        renderLogList("treatment-log", TREATMENTS, "data-remove-treatment", "type");
        renderHealthObsLog(); renderHarvestTable(); renderOverviewStats(); renderOperationsSummary();
    } catch(error) {
        if(error.message !== "Session expired") console.error("Crop operations load failed:", error);
    }
}

async function loadLivestockOperations(){
    try {
        const data = await opRequest("/livestock");
        replaceArray(LIVESTOCK,(data.batches||[]).map(x=>({id:x.id,name:x.name,size:x.size,purpose:x.purpose,stage:x.stage,status:x.status,initialCount:x.initialCount,currentCount:x.currentCount,lifecycleStatus:x.lifecycleStatus||"Active"})));
        replaceArray(LIVESTOCK_HEALTH,(data.health||[]).map(x=>({id:x.id,batch:x.batch,text:x.text,who:x.who,time:opTime(x.createdAt)})));
        replaceArray(VAX,(data.vaccinations||[]).map(x=>({id:x.id,batch:x.batch,vaccine:x.vaccine,due:opDate(x.due),status:x.status})));
        replaceArray(LIVESTOCK_LOG,(data.logs||[]).map(x=>({id:x.id,text:x.text,who:x.who,time:opTime(x.createdAt),type:x.type})));
        replaceArray(PRODUCTION,(data.production||[]).map(x=>({id:x.id,batch:x.batch,metric:x.metric,value:x.value,date:opDate(x.date)})));
        replaceArray(BREEDING,(data.breeding||[]).map(x=>({id:x.id,batch:x.batch,event:x.event,date:opDate(x.date),notes:x.notes})));
        replaceArray(LIVESTOCK_TRANSACTIONS,(data.transactions||[]).map(x=>({...x,date:opDate(x.occurredAt)})));
        renderOperationSelectors(); renderOperationTransactionLog("livestock-transaction-log",LIVESTOCK_TRANSACTIONS);
        renderLivestockGrid(); renderLogList("livestock-health-log", LIVESTOCK_HEALTH, "data-remove-livestock-health");
        renderVaxTable(); renderLogList("livestock-log", LIVESTOCK_LOG, "data-remove-livestock-log");
        renderProductionTable(); renderBreedingLog(); renderOverviewStats(); renderOperationsSummary();
    } catch(error) {
        if(error.message !== "Session expired") console.error("Livestock operations load failed:", error);
    }
}

async function loadInventoryOperations(){
    try {
        const data = await opRequest("/inventory");
        replaceArray(STOCK,(data.items||[]).map(x=>({id:x.id,item:x.item,cat:x.category,qty:Number(x.quantity),unit:x.unit,reorder:Number(x.reorder)})));
        INVENTORY_USAGE = (data.usage||[]);
        replaceArray(SUPPLIERS,(data.suppliers||[]).map(x=>({id:x.id,name:x.name,contact:x.contact,category:x.category})));
        replaceArray(PO_LOG,(data.purchases||[]).map(x=>({id:x.id,type:x.type,text:x.text,who:x.who,time:opTime(x.createdAt),status:x.status})));
        replaceArray(COSTS,(data.costs||[]).map(x=>({id:x.id,date:opDate(x.date),category:x.category,desc:x.description,amount:Number(x.amount)})));
        replaceArray(INVENTORY_TRANSACTIONS,(data.transactions||[]).map(x=>({...x,date:opDate(x.occurredAt)})));
        try {
            const summaryData=await opRequest("/inventory/summary");
            INVENTORY_SUMMARY=Array.isArray(summaryData.summary)?summaryData.summary:[];
        } catch(summaryError) { console.error("Inventory summary load failed:",summaryError); INVENTORY_SUMMARY=[]; }
        renderOperationSelectors(); renderOperationTransactionLog("inventory-transaction-log",INVENTORY_TRANSACTIONS);
        renderStockTable(); renderSuppliersTable(); renderPoLog(); populatePurchaseReceiveSelect(); renderPendingApprovals(); renderSupplierStatus();
        renderInventorySummary();
        populateCostMonthFilter(); renderFinanceGrid(); renderCostTable(); renderUsageLog(); renderOverviewStats(); renderOperationsSummary();
    } catch(error) {
        if(error.message !== "Session expired") console.error("Inventory operations load failed:", error);
    }
}

async function loadTaskOperations(){
    try {
        const data = await opRequest("/tasks");
        replaceArray(TASKS,(data.tasks||[]).map(x=>({id:x.id,title:x.title,link:x.link,assignee:x.assignee,priority:x.priority,deadline:opDate(x.deadline),status:x.status})));
        replaceArray(TASK_HISTORY,(data.history||[]).map(x=>({id:x.id,farmTaskId:x.farmTaskId,action:x.action,status:x.status,changedBy:x.changedBy,createdAt:x.createdAt})));
        renderTaskTable(); renderTasksToday(); renderTaskHistory(); renderOverviewStats();
    } catch(error) {
        if(error.message !== "Session expired") console.error("Task operations load failed:", error);
    }
}

async function loadActivityTrend(){
    try {
        const data = await opRequest("/activity-trend?days=14");
        if (typeof renderActivityTrend === "function") renderActivityTrend(data.trend || []);
    } catch (error) {
        if (error.message !== "Session expired") {
            console.error("Activity trend load failed:", error);
            if (typeof renderActivityTrend === "function") renderActivityTrend([]);
        }
    }
}

function renderCountSummaries(cropRows,livestockRows){
    const num=v=>v===null||v===undefined?"—":escapeHtml(v);
    const crop=document.querySelector("#crop-summary-table tbody");
    if(crop) crop.innerHTML=cropRows.length?cropRows.map(r=>`<tr><td>${escapeHtml(r.crop)} · ${escapeHtml(r.field)}</td><td>${num(r.startingCount)}</td><td>${num(r.losses)}</td><td>${num(r.harvested)}</td><td>${num(r.adjustments)}</td><td><strong>${num(r.currentCount)}</strong></td><td>${escapeHtml(r.harvestStatus)}</td></tr>`).join(""):`<tr><td colspan="7" style="color:var(--text-muted);">No plantings yet.</td></tr>`;
    const live=document.querySelector("#livestock-summary-table tbody");
    if(live) live.innerHTML=livestockRows.length?livestockRows.map(r=>`<tr><td>${escapeHtml(r.name)}</td><td>${num(r.startingCount)}</td><td>${num(r.births)}</td><td>${num(r.mortality)}</td><td>${num(r.sales)}</td><td>${num(r.transfers)}</td><td>${num(r.adjustments)}</td><td><strong>${num(r.currentCount)}</strong></td></tr>`).join(""):`<tr><td colspan="8" style="color:var(--text-muted);">No livestock batches yet.</td></tr>`;
}

async function loadCountSummaries(){
    try{
        const [c,l]=await Promise.all([opRequest("/crops/summary"),opRequest("/livestock/summary")]);
        renderCountSummaries(Array.isArray(c.summary)?c.summary:[],Array.isArray(l.summary)?l.summary:[]);
    }catch(error){ if(error.message!=="Session expired") console.error("Count summaries load failed:",error); }
}

async function loadFieldsAndAssets(){
    try {
        const data = await opRequest("/fields-assets");
        replaceArray(FIELDS,(data.fields||[]).map(x=>({id:String(x.id),name:x.name,size:x.size,crop:x.crop,stage:x.stage,status:x.status})));
        replaceArray(ASSETS,(data.assets||[]).map(x=>({id:String(x.id),name:x.name,type:x.type,location:x.location,status:x.status})));
        renderFieldGrid(); renderAssetsTable(); renderOverviewStats(); populateQuickLogFieldSelect();
    } catch(error) {
        if(error.message !== "Session expired") console.error("Fields and assets load failed:", error);
    }
}

async function loadAllOperations(){
    await Promise.all([loadCropOperations(),loadLivestockOperations(),loadInventoryOperations(),loadTaskOperations(),loadFieldsAndAssets(),loadActivityTrend(),loadCountSummaries()]);
    if (typeof renderPerformanceCharts === "function") renderPerformanceCharts();
}

function stringField(form,id){ return form.querySelector(`#${id}`)?.value.trim() || ""; }

function updateCropConsumableRequirements(){
    const type=document.getElementById("treatment-type");
    const item=document.getElementById("treatment-inventory-item");
    const quantity=document.getElementById("treatment-inventory-quantity");
    if(!type||!item||!quantity)return;
    const needsStock=["Fertilization","Pesticide"].includes(type.value);
    item.required=needsStock;
    quantity.required=needsStock||Boolean(item.value);
}

function cropExportSheets(){
    const stageRows = STAGES.flatMap(stage => PLANTING
        .filter(planting => planting.stage === stage && planting.lifecycleStatus === "Active")
        .map(planting => [planting.id, stage, planting.crop, planting.field, planting.planted, planting.harvest, planting.currentCount, planting.lifecycleStatus, planting.status]));

    return [
        { name:"Crop Register", headers:["ID","Crop","Variety","Registered date","Notes"], rows:CROP_VARIETIES.map(item=>[item.id,item.crop,item.variety,opDate(item.createdAt),item.notes]) },
        { name:"Growth Stage Board", headers:["ID","Growth stage","Crop","Field","Planted","Expected harvest","Current plants","Lifecycle","Status"], rows:stageRows },
        { name:"Planting Schedule", headers:["ID","Crop","Field","Planted","Expected harvest","Growth stage","Initial plants","Current plants","Lifecycle","Status"], rows:PLANTING.map(item=>[item.id,item.crop,item.field,item.planted,item.harvest,item.stage,item.initialCount,item.currentCount,item.lifecycleStatus,item.status]) },
        { name:"Crop Events", headers:["ID","Event","Planting","Quantity","Unit","Date","Reason","Recorded by"], rows:CROP_TRANSACTIONS.map(item=>[item.id,item.action,item.relatedRecordId,item.quantity,item.unit,opDate(item.occurredAt),item.reason,item.performedBy]) },
        { name:"Treatment Log", headers:["ID","Crop","Date","Type","Details","Logged by","Recorded at"], rows:TREATMENTS.map(item=>[item.id,item.crop,item.date,item.type,item.text,item.who,item.time]) },
        { name:"Health Observations", headers:["ID","Crop","Field","Date","Severity","Observation","Observed by","Recorded at"], rows:HEALTH_OBS.map(item=>[item.id,item.crop,item.field,item.date,item.severity,item.text,item.who,item.time]) },
        { name:"Harvest Records", headers:["ID","Crop","Field","Harvest date","Yield","Unit"], rows:HARVESTS.map(item=>[item.id,item.crop,item.field,item.date,item.qty,item.unit]) }
    ];
}

function cropExportEscape(value){
    return String(value ?? "")
        .replace(/[\u0000-\u0008\u000B\u000C\u000E-\u001F]/g, "")
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;")
        .replace(/'/g, "&#39;");
}

function pdfPreviewToolbar(downloadFunction){
    return `<nav class="pdf-toolbar" aria-label="PDF report actions"><span>Report preview</span><div><button type="button" onclick="window.opener.${downloadFunction}()">Download PDF</button><button type="button" onclick="window.close()">Close preview</button></div></nav>`;
}

function createPdfDocument(){
    const JsPdf = window.jspdf?.jsPDF;
    if (!JsPdf) throw new Error("The PDF generator did not load. Refresh the page and try again.");
    return new JsPdf({orientation:"landscape",unit:"pt",format:"a4"});
}

function addPdfTable(doc,options){
    const autoTable = window.autoTable || window.jspdfAutotable?.autoTable;
    if (typeof autoTable === "function") return autoTable(doc,options);
    if (typeof doc.autoTable === "function") return doc.autoTable(options);
    throw new Error("The PDF table generator did not load. Refresh the page and try again.");
}

function addPdfTitle(doc, title, subtitle){
    const pageWidth = doc.internal.pageSize.getWidth();
    doc.setFont("helvetica","bold");
    doc.setFontSize(20);
    doc.text(title, 40, 38);
    doc.setFont("helvetica","normal");
    doc.setFontSize(9);
    doc.setTextColor(85,98,91);
    doc.text(subtitle, 40, 54);
    doc.setTextColor(24,32,29);
    return pageWidth;
}

function downloadCropPdf(){
    if (!canExportFarmPdfs()){
        showToast("Your role is not allowed to export farm PDFs.","error");
        return;
    }

    try {
        const doc = createPdfDocument();
        const sheets = cropExportSheets();
        sheets.forEach((sheet,index)=>{
            if (index > 0) doc.addPage();
            addPdfTitle(doc,sheet.name,`Crop Lifecycle & Planning · ${new Date().toLocaleDateString()}`);
            addPdfTable(doc,{
                startY:68,
                head:[sheet.headers],
                body:sheet.rows.length ? sheet.rows.map(row=>row.map(value=>String(value ?? ""))) : [["No records"]],
                theme:"grid",
                styles:{font:"helvetica",fontSize:8,cellPadding:5,overflow:"linebreak"},
                headStyles:{fillColor:[32,112,82],textColor:255,fontStyle:"bold"},
                margin:{left:40,right:40,bottom:36}
            });
        });
        doc.save(`crop-lifecycle-planning-${todayISO()}.pdf`);
        showToast("Crop lifecycle PDF downloaded.","success");
    } catch(error) {
        console.error("Crop PDF download failed:",error);
        showToast(error.message || "Could not download the crop PDF.","error");
    }
}

async function svgChartToPng(svg){
    const copy = svg.cloneNode(true);
    const viewBox = (copy.getAttribute("viewBox") || "0 0 620 245").split(/[ ,]+/).map(Number);
    const width = Math.max(1,viewBox[2] || 620);
    const height = Math.max(1,viewBox[3] || 245);
    copy.setAttribute("xmlns","http://www.w3.org/2000/svg");
    copy.setAttribute("width",String(width));
    copy.setAttribute("height",String(height));
    const style = document.createElementNS("http://www.w3.org/2000/svg","style");
    style.textContent = ".chart-grid-line{stroke:#dce4df;stroke-width:1}.chart-axis{stroke:#aebbb3;stroke-width:1}.chart-bar{fill:#15805d}.chart-bar.warn{fill:#c27b13}.chart-bar.danger{fill:#bb3d32}.chart-reorder{fill:#b9c6bf}.chart-trend-line{stroke:#15805d;stroke-width:2.5;fill:none}.chart-trend-point{fill:#15805d;stroke:#fff;stroke-width:2}.chart-label{fill:#52615a;font-size:11px;font-family:Arial,sans-serif}.chart-value{fill:#18201d;font-size:11px;font-weight:bold;font-family:Arial,sans-serif}";
    copy.insertBefore(style,copy.firstChild);

    const image = new Image();
    const source = new XMLSerializer().serializeToString(copy);
    image.src = `data:image/svg+xml;charset=utf-8,${encodeURIComponent(source)}`;
    await new Promise((resolve,reject)=>{
        image.onload = resolve;
        image.onerror = ()=>reject(new Error("A farm chart could not be rendered in the PDF."));
    });

    const canvas = document.createElement("canvas");
    canvas.width = width * 2;
    canvas.height = height * 2;
    const context = canvas.getContext("2d");
    context.scale(2,2);
    context.fillStyle = "#ffffff";
    context.fillRect(0,0,width,height);
    context.drawImage(image,0,0,width,height);
    return canvas.toDataURL("image/png");
}

async function downloadOverviewPdf(){
    if (!canExportFarmPdfs()){
        showToast("Your role is not allowed to export farm PDFs.","error");
        return;
    }

    try {
        const doc = createPdfDocument();
        const margin = 40;
        addPdfTitle(doc,"Farm Overview Report",`Generated ${new Date().toLocaleString()}`);

        const farm = FARMS[0] || {};
        const farmDetails = [
            ["Farm ID",farm.id],
            ["Farm name",farm.name],
            ["Location",farm.location],
            ["Farm type",farm.type],
            ["Area",[farm.area,farm.areaUnit].filter(value=>value !== undefined && value !== "").join(" ") || farm.size],
            ["Primary crop",farm.primaryCrop],
            ["Owner ID",farm.ownerId]
        ].filter(([,value])=>value !== undefined && value !== null && value !== "");
        addPdfTable(doc,{
            startY:72,
            head:[["Farm information","Details"]],
            body:farmDetails.length ? farmDetails.map(row=>row.map(value=>String(value))) : [["Farm","Details are not available"]],
            theme:"grid",styles:{fontSize:8,cellPadding:5},
            headStyles:{fillColor:[32,112,82],textColor:255},margin:{left:margin,right:margin}
        });

        const stats = [...document.querySelectorAll("#snapshot-grid .stat-card")].map(card=>[
            card.querySelector(".stat-label")?.textContent || "",
            card.querySelector(".stat-value")?.textContent || "",
            card.querySelector(".stat-sub")?.textContent || ""
        ]);
        let startY = doc.lastAutoTable.finalY + 18;
        addPdfTable(doc,{
            startY,
            head:[["Current farm metrics","Value","Details"]],
            body:stats.length ? stats : [["Overview metrics","","Not available"]],
            theme:"grid",styles:{fontSize:8,cellPadding:5},
            headStyles:{fillColor:[32,112,82],textColor:255},margin:{left:margin,right:margin}
        });

        const charts = [...document.querySelectorAll("#panel-overview .performance-chart-card")];
        let chartsOnPage = 0;
        for (const card of charts){
            const wide = card.classList.contains("performance-chart-wide");
            if (chartsOnPage === 0 || chartsOnPage >= 2 || wide){
                doc.addPage();
                addPdfTitle(doc,"Farm performance graphs",`Farm · ${farm.name || "Current farm"}`);
                chartsOnPage = 0;
            }
            const pageWidth = doc.internal.pageSize.getWidth();
            const chartWidth = wide ? pageWidth - margin * 2 : (pageWidth - margin * 2 - 20) / 2;
            const x = wide ? margin : margin + chartsOnPage * (chartWidth + 20);
            const y = 84;
            const title = card.querySelector("h3")?.textContent || "Farm chart";
            const description = card.querySelector(".performance-chart-head p")?.textContent || "";
            doc.setFont("helvetica","bold");
            doc.setFontSize(12);
            doc.text(title,x,y);
            doc.setFont("helvetica","normal");
            doc.setFontSize(8);
            doc.setTextColor(85,98,91);
            doc.text(description,x,y+13);
            doc.setTextColor(24,32,29);

            const svg = card.querySelector(".performance-chart svg");
            if (svg){
                const png = await svgChartToPng(svg);
                const viewBox = svg.viewBox?.baseVal;
                const chartHeight = chartWidth * (viewBox?.width ? viewBox.height / viewBox.width : 0.4);
                doc.addImage(png,"PNG",x,y+20,chartWidth,chartHeight);
            } else {
                doc.text(card.querySelector(".chart-empty")?.textContent || "No chart data available.",x,y+36);
            }
            chartsOnPage = wide ? 2 : chartsOnPage + 1;
        }

        doc.save(`farm-overview-${todayISO()}.pdf`);
        showToast("Farm overview PDF downloaded.","success");
    } catch(error) {
        console.error("Overview PDF download failed:",error);
        showToast(error.message || "Could not download the farm overview PDF.","error");
    }
}

function downloadCropExcel(){
    if (!canExportFarmPdfs()){
        showToast("Your role is not allowed to export farm reports.","error");
        return;
    }

    const sheets = cropExportSheets();
    const workbook = `<?xml version="1.0"?><?mso-application progid="Excel.Sheet"?>
<Workbook xmlns="urn:schemas-microsoft-com:office:spreadsheet" xmlns:o="urn:schemas-microsoft-com:office:office" xmlns:x="urn:schemas-microsoft-com:office:excel" xmlns:ss="urn:schemas-microsoft-com:office:spreadsheet">
<Styles><Style ss:ID="Header"><Font ss:Bold="1"/></Style><Style ss:ID="Date"><NumberFormat ss:Format="Short Date"/></Style></Styles>
${sheets.map(sheet=>{
    const rows = [sheet.headers, ...sheet.rows];
    return `<Worksheet ss:Name="${cropExportEscape(sheet.name)}"><Table>${rows.map((row,rowIndex)=>`<Row>${row.map(value=>{
        const header = rowIndex === 0 ? ' ss:StyleID="Header"' : "";
        if (rowIndex > 0 && typeof value === "number" && Number.isFinite(value)) return `<Cell${header}><Data ss:Type="Number">${value}</Data></Cell>`;
        const date = typeof value === "string" && /^\d{4}-\d{2}-\d{2}$/.test(value) && !Number.isNaN(Date.parse(`${value}T00:00:00`));
        if (date) return `<Cell ss:StyleID="Date"><Data ss:Type="DateTime">${value}T00:00:00.000</Data></Cell>`;
        return `<Cell${header}><Data ss:Type="String">${cropExportEscape(value)}</Data></Cell>`;
    }).join("")}</Row>`).join("")}</Table></Worksheet>`;
}).join("")}
</Workbook>`;
    const blob = new Blob(["\uFEFF", workbook], {type:"application/vnd.ms-excel;charset=utf-8"});
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = `crop-lifecycle-planning-${todayISO()}.xls`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    setTimeout(()=>URL.revokeObjectURL(url), 1000);
}

function printCropPdf(){
    if (!canExportFarmPdfs()){
        showToast("Your role is not allowed to view farm PDFs.","error");
        return;
    }

    const printWindow = window.open("", "_blank");
    if (!printWindow){
        showToast("Allow pop-ups to export the PDF.", "error");
        return;
    }

    const sections = cropExportSheets().map(sheet=>{
        const header = sheet.headers.map(value=>`<th>${cropExportEscape(value)}</th>`).join("");
        const rows = sheet.rows.length
            ? sheet.rows.map(row=>`<tr>${row.map(value=>`<td>${cropExportEscape(value)}</td>`).join("")}</tr>`).join("")
            : `<tr><td colspan="${sheet.headers.length}">No records</td></tr>`;
        return `<section><h2>${cropExportEscape(sheet.name)}</h2><table><thead><tr>${header}</tr></thead><tbody>${rows}</tbody></table></section>`;
    }).join("");

    printWindow.document.open();
    printWindow.document.write(`<!doctype html><html><head><meta charset="utf-8"><title>Crop Lifecycle &amp; Planning</title><style>
        @page{size:landscape;margin:12mm}body{font:12px Arial,sans-serif;color:#18201d;margin:0}.pdf-toolbar{position:sticky;top:0;display:flex;justify-content:space-between;align-items:center;gap:12px;padding:12px 18px;background:#18201d;color:#fff}.pdf-toolbar div{display:flex;gap:8px}.pdf-toolbar button{padding:8px 12px;border:0;border-radius:4px;background:#e9f0eb;color:#18201d;font-weight:700;cursor:pointer}main{padding:18px}h1{font-size:22px;margin:0 0 4px}h2{font-size:16px;margin:20px 0 8px}p{color:#52615a;margin:0 0 18px}section{break-inside:avoid}table{width:100%;border-collapse:collapse;font-size:10px}th,td{border:1px solid #aebbb3;padding:5px;text-align:left;vertical-align:top}th{background:#e9f0eb}thead{display:table-header-group}@media print{.pdf-toolbar{display:none}main{padding:0}}
        </style></head><body>${pdfPreviewToolbar("downloadCropPdf")}<main><h1>Crop Lifecycle &amp; Planning</h1><p>Generated ${cropExportEscape(new Date().toLocaleString())}</p>${sections}</main></body></html>`);
    printWindow.document.close();
}

function printOverviewPdf(){
    if (!canExportFarmPdfs()){
        showToast("Your role is not allowed to view farm PDFs.","error");
        return;
    }

    const printWindow = window.open("", "_blank");
    if (!printWindow){
        showToast("Allow pop-ups to export the PDF.", "error");
        return;
    }

    const farm = FARMS[0] || {};
    const farmDetails = [
        ["Farm ID", farm.id],
        ["Farm name", farm.name],
        ["Location", farm.location],
        ["Farm type", farm.type],
        ["Area", [farm.area, farm.areaUnit].filter(value=>value !== undefined && value !== "").join(" ") || farm.size],
        ["Primary crop", farm.primaryCrop],
        ["Owner ID", farm.ownerId]
    ].filter(([, value])=>value !== undefined && value !== null && value !== "");

    const farmRows = farmDetails.map(([label, value])=>`<tr><th>${cropExportEscape(label)}</th><td>${cropExportEscape(value)}</td></tr>`).join("")
        || `<tr><td colspan="2">Farm details are not available.</td></tr>`;
    const stats = [...document.querySelectorAll("#snapshot-grid .stat-card")].map(card=>({
        label:card.querySelector(".stat-label")?.textContent || "",
        value:card.querySelector(".stat-value")?.textContent || "",
        detail:card.querySelector(".stat-sub")?.textContent || ""
    }));
    const statsMarkup = stats.length
        ? `<div class="stats">${stats.map(stat=>`<article><strong>${cropExportEscape(stat.value)}</strong><span>${cropExportEscape(stat.label)}</span><small>${cropExportEscape(stat.detail)}</small></article>`).join("")}</div>`
        : `<p>Overview metrics are not available.</p>`;
    const charts = [...document.querySelectorAll("#panel-overview .performance-chart-card")].map(card=>{
        const title = card.querySelector("h3")?.textContent || "Farm chart";
        const description = card.querySelector(".performance-chart-head p")?.textContent || "";
        const chart = card.querySelector(".performance-chart")?.innerHTML || "No chart data available.";
        const wide = card.classList.contains("performance-chart-wide") ? " wide" : "";
        return `<article class="chart${wide}"><h2>${cropExportEscape(title)}</h2><p>${cropExportEscape(description)}</p><div class="chart-content">${chart}</div></article>`;
    }).join("");

    printWindow.document.open();
    printWindow.document.write(`<!doctype html><html><head><meta charset="utf-8"><title>Farm Overview Report</title><style>
        @page{size:landscape;margin:12mm}*{box-sizing:border-box}body{font:12px Arial,sans-serif;color:#18201d;margin:0}.pdf-toolbar{position:sticky;top:0;display:flex;justify-content:space-between;align-items:center;gap:12px;padding:12px 18px;background:#18201d;color:#fff}.pdf-toolbar div{display:flex;gap:8px}.pdf-toolbar button{padding:8px 12px;border:0;border-radius:4px;background:#e9f0eb;color:#18201d;font-weight:700;cursor:pointer}main{padding:18px}h1{font-size:24px;margin:0 0 4px}h2{font-size:15px;margin:0 0 5px}p{color:#52615a;margin:0 0 10px}.generated{margin:0 0 18px}.farm-info{width:100%;border-collapse:collapse;margin:8px 0 20px}.farm-info th,.farm-info td{border:1px solid #aebbb3;padding:6px;text-align:left}.farm-info th{width:22%;background:#e9f0eb}.stats{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:8px;margin:10px 0 20px}.stats article{border:1px solid #aebbb3;padding:8px;display:flex;flex-direction:column;gap:4px}.stats strong{font-size:18px}.stats small{color:#52615a}.chart-grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px}.chart{border:1px solid #aebbb3;padding:10px;break-inside:avoid}.chart.wide{grid-column:1/-1}.chart-content{height:220px;display:flex;align-items:center;justify-content:center}.chart-content svg{width:100%;height:210px}.chart-grid-line{stroke:#dce4df;stroke-width:1}.chart-axis{stroke:#aebbb3;stroke-width:1}.chart-bar{fill:#15805d}.chart-bar.warn{fill:#c27b13}.chart-bar.danger{fill:#bb3d32}.chart-reorder{fill:#b9c6bf}.chart-trend-line{stroke:#15805d;stroke-width:2.5;fill:none}.chart-trend-point{fill:#15805d;stroke:#fff;stroke-width:2}.chart-label{fill:#52615a;font-size:11px;font-family:Arial,sans-serif}.chart-value{fill:#18201d;font-size:11px;font-weight:bold;font-family:Arial,sans-serif}.chart-empty{color:#52615a;text-align:center;padding:1rem}.chart-legend{display:flex;justify-content:center;gap:1rem;margin-top:4px;font-size:10px;color:#52615a}.chart-legend-item{display:inline-flex;align-items:center;gap:4px}.chart-legend-dot{width:8px;height:8px;background:#15805d}.chart-legend-dot.reorder{background:#b9c6bf}@media print{.pdf-toolbar{display:none}main{padding:0}}
        </style></head><body>${pdfPreviewToolbar("downloadOverviewPdf")}<main><h1>Farm Overview Report</h1><p class="generated">Generated ${cropExportEscape(new Date().toLocaleString())}</p><h2>Farm information</h2><table class="farm-info"><tbody>${farmRows}</tbody></table><h2>Current farm metrics</h2>${statsMarkup}<h2>Farm performance graphs</h2><div class="chart-grid">${charts || "<p>No farm charts are available.</p>"}</div></main></body></html>`);
    printWindow.document.close();
}

function initRealOperationForms(){
    const treatmentType=document.getElementById("treatment-type");
    const treatmentItem=document.getElementById("treatment-inventory-item");
    treatmentType?.addEventListener("change",updateCropConsumableRequirements);
    treatmentItem?.addEventListener("change",updateCropConsumableRequirements);
    updateCropConsumableRequirements();

    ["export-overview-pdf","export-crop-pdf","export-crop-excel"].forEach(buttonId=>{
        const button = document.getElementById(buttonId);
        if (button && !canExportFarmPdfs()) button.hidden = true;
    });

    document.addEventListener("submit", async event => {
        const form=event.target;
        const id=form?.id;
        const handlers={
            "variety-form": async()=>{await opPost("/crops/varieties",{crop:stringField(form,"var-crop"),variety:stringField(form,"var-name"),notes:stringField(form,"var-notes")});},
            "planting-form": async()=>{await opPost("/crops/plantings",{crop:stringField(form,"pl-crop"),field:stringField(form,"pl-field"),planted:form.querySelector("#pl-planted").value,expectedHarvest:form.querySelector("#pl-harvest").value,stage:form.querySelector("#pl-stage").value,initialCount:Number(form.querySelector("#pl-count").value)});},
            "crop-event-form": async()=>{await opPost("/crops/plantings/events",{plantingId:Number(form.querySelector("#crop-event-planting").value),action:form.querySelector("#crop-event-action").value,quantity:Number(form.querySelector("#crop-event-count").value),date:form.querySelector("#crop-event-date").value,reason:stringField(form,"crop-event-reason"),who:currentUserName()});},
            "treatment-form": async()=>{const itemId=form.querySelector("#treatment-inventory-item").value;const plantingId=form.querySelector("#treatment-planting").value;await opPost("/crops/activities",{crop:form.querySelector("#treatment-crop").value,type:form.querySelector("#treatment-type").value,text:stringField(form,"treatment-text"),who:stringField(form,"treatment-who"),eventDate:form.querySelector("#treatment-date").value,zoneId:form.querySelector("#treatment-zone")?.value?Number(form.querySelector("#treatment-zone").value):null,inventoryItemId:itemId?Number(itemId):null,inventoryQuantity:itemId?Number(form.querySelector("#treatment-inventory-quantity").value):null,plantingId:plantingId?Number(plantingId):null});},
            "health-obs-form": async()=>{await opPost("/crops/observations",{crop:form.querySelector("#obs-crop").value,field:stringField(form,"obs-field"),severity:form.querySelector("#obs-severity").value,text:stringField(form,"obs-text"),who:stringField(form,"obs-who"),eventDate:form.querySelector("#obs-date").value});},
            "harvest-form": async()=>{const planting=PLANTING.find(x=>String(x.id)===form.querySelector("#hv-planting").value);if(!planting)throw new Error("Select an active planting to harvest.");await opPost("/crops/plantings/events",{plantingId:planting.id,action:"Harvest",quantity:Number(form.querySelector("#hv-plants").value),date:form.querySelector("#hv-date").value,reason:"Harvest record",yield:Number(form.querySelector("#hv-qty").value),yieldUnit:stringField(form,"hv-unit"),who:currentUserName()});},
            "livestock-form": async()=>{await opPost("/livestock/batches",{name:stringField(form,"ls-name"),size:stringField(form,"ls-size"),purpose:stringField(form,"ls-purpose"),stage:stringField(form,"ls-stage"),initialCount:Number(form.querySelector("#ls-count").value)});},
            "livestock-health-form": async()=>{await opPost("/livestock/health",{batch:stringField(form,"lh-batch"),text:stringField(form,"lh-text"),who:stringField(form,"lh-who")});},
            "breeding-form": async()=>{await opPost("/livestock/breeding",{batch:stringField(form,"br-batch"),event:form.querySelector("#br-event").value,date:form.querySelector("#br-date").value,notes:stringField(form,"br-notes")});},
            "vax-form": async()=>{await opPost("/livestock/vaccinations",{batch:stringField(form,"vax-batch"),vaccine:stringField(form,"vax-vaccine"),due:form.querySelector("#vax-due").value});},
            "livestock-log-form": async()=>{await opPost("/livestock/feed-usage",{batchId:Number(form.querySelector("#feed-batch").value),inventoryItemId:Number(form.querySelector("#feed-inventory-item").value),quantity:Number(form.querySelector("#feed-quantity").value),date:form.querySelector("#feed-date").value,usedFor:stringField(form,"feed-used-for"),who:currentUserName()});},
            "livestock-event-form": async()=>{if(form.querySelector("#livestock-event-action").value==="Transfer"&&!stringField(form,"livestock-event-destination")){throw new Error("Enter where the animals are being transferred to.");}await opPost("/livestock/events",{batchId:Number(form.querySelector("#livestock-event-batch").value),action:form.querySelector("#livestock-event-action").value,quantity:Number(form.querySelector("#livestock-event-count").value),date:form.querySelector("#livestock-event-date").value,destination:stringField(form,"livestock-event-destination"),notes:stringField(form,"livestock-event-notes"),who:currentUserName()});},
            "production-form": async()=>{await opPost("/livestock/production",{batch:stringField(form,"prod-batch"),metric:stringField(form,"prod-metric"),value:stringField(form,"prod-value"),date:form.querySelector("#prod-date").value});},
            "stock-form": async()=>{await opPost("/inventory/items",{item:stringField(form,"stock-item"),category:stringField(form,"stock-cat"),quantity:Number(form.querySelector("#stock-qty").value),unit:stringField(form,"stock-unit"),reorder:Number(form.querySelector("#stock-reorder").value)});},
            "stock-usage-form": async()=>{await opPost("/inventory/usage",{item:"",inventoryItemId:Number(form.querySelector("#usage-item").value),quantity:Number(form.querySelector("#usage-qty").value),unit:"",usedFor:stringField(form,"usage-for"),who:currentUserName(),date:form.querySelector("#usage-date").value,zoneId:form.querySelector("#usage-zone")?.value?Number(form.querySelector("#usage-zone").value):null});},
            "inventory-movement-form": async()=>{await opPost("/inventory/transactions",{inventoryItemId:Number(form.querySelector("#movement-item").value),type:form.querySelector("#movement-type").value,quantity:Number(form.querySelector("#movement-quantity").value),date:form.querySelector("#movement-date").value,reference:stringField(form,"movement-reference"),notes:stringField(form,"movement-notes")});},
            "supplier-form": async()=>{await opPost("/inventory/suppliers",{name:stringField(form,"sup-name"),contact:stringField(form,"sup-contact"),category:stringField(form,"sup-cat")});},
            "po-form": async()=>{await opPost("/inventory/purchases",{type:form.querySelector("#po-type").value,text:stringField(form,"po-text"),who:stringField(form,"po-who")});},
            "purchase-receive-form": async()=>{const purchaseId=Number(form.querySelector("#receive-purchase").value);await opPost(`/inventory/purchases/${purchaseId}/receive`,{purchaseId,inventoryItemId:Number(form.querySelector("#receive-inventory-item").value),quantity:Number(form.querySelector("#receive-quantity").value),date:form.querySelector("#receive-date").value,notes:stringField(form,"receive-notes")});},
            "cost-form": async()=>{await opPost("/inventory/costs",{date:form.querySelector("#cost-date").value,category:form.querySelector("#cost-category").value,description:stringField(form,"cost-desc"),amount:Number(form.querySelector("#cost-amount").value)});},
            "field-form": async()=>{await opPost("/fields",{name:stringField(form,"field-name"),size:stringField(form,"field-size"),crop:stringField(form,"field-crop"),stage:stringField(form,"field-stage")});},
            "asset-form": async()=>{await opPost("/assets",{name:stringField(form,"asset-name"),type:form.querySelector("#asset-type").value,location:stringField(form,"asset-location")});},
            "full-task-form": async()=>{await opPost("/tasks",{title:stringField(form,"ft-title"),link:stringField(form,"ft-link"),assignee:stringField(form,"ft-assignee"),priority:form.querySelector("#ft-priority").value,deadline:form.querySelector("#ft-deadline").value});}
        };
        if(!handlers[id]) return;
        event.preventDefault();
        event.stopImmediatePropagation();
        const button=form.querySelector("button[type=submit]"); if(button) button.disabled=true;
        try { await handlers[id](); form.reset(); setCropDateDefaults(); updateCropConsumableRequirements(); await loadAllOperations(); showToast("Saved successfully.","success"); }
        catch(error){ if(error.message!=="Session expired") showToast(explainConnectionError(error,"save this record")); }
        finally { if(button) button.disabled=false; }
    }, true);

    document.addEventListener("change", async event => {
        const sel=event.target.closest("[data-asset-status]"); if(!sel) return;
        const row=sel.closest("[data-id]"); if(!row) return;
        event.stopImmediatePropagation();
        try { await opPut(`/assets/${encodeURIComponent(row.dataset.id)}/status`,{status:sel.value}); await loadFieldsAndAssets(); showToast("Asset status updated.","success"); }
        catch(error){ if(error.message!=="Session expired") showToast(explainConnectionError(error,"update the asset status")); await loadFieldsAndAssets(); }
    }, true);

    document.getElementById("export-crop-pdf")?.addEventListener("click", printCropPdf);
    document.getElementById("export-crop-excel")?.addEventListener("click", downloadCropExcel);
    document.getElementById("export-overview-pdf")?.addEventListener("click", printOverviewPdf);

    document.addEventListener("click", async event => {
        const removeMap={
            "data-remove-variety":"/crops/varieties/",
            "data-remove-planting":"/crops/plantings/",
            "data-remove-treatment":"/crops/activities/",
            "data-remove-obs":"/crops/observations/",
            "data-remove-harvest":"/crops/harvests/",
            "data-remove-livestock":"/livestock/batches/",
            "data-remove-livestock-health":"/livestock/health/",
            "data-remove-breeding":"/livestock/breeding/",
            "data-remove-vax":"/livestock/vaccinations/",
            "data-remove-livestock-log":"/livestock/logs/",
            "data-remove-production":"/livestock/production/",
            "data-remove-stock":"/inventory/items/",
            "data-remove-supplier":"/inventory/suppliers/",
            "data-remove-po":"/inventory/purchases/",
            "data-remove-task":"/tasks/",
            "data-remove-field":"/fields/",
            "data-remove-asset":"/assets/"
        };
        const poStatus=event.target.closest("[data-po-status]");
        if(poStatus){
            const row=poStatus.closest("[data-id]"); if(!row) return;
            event.preventDefault(); event.stopImmediatePropagation();
            const target=poStatus.dataset.poStatus;
            if(target==="Cancelled"&&!window.confirm("Cancel this purchase? It stays in the history as Cancelled.")) return;
            try { await opPut(`/inventory/purchases/${encodeURIComponent(row.dataset.id)}/status`,{status:target}); await loadInventoryOperations(); showToast(target==="Placed"?"Marked as placed. Receive it when the goods arrive.":"Purchase cancelled.","success"); }
            catch(error){ if(error.message!=="Session expired") showToast(error.message||explainConnectionError(error,"update the purchase")); }
            return;
        }
        const poReceive=event.target.closest("[data-po-receive]");
        if(poReceive){
            const row=poReceive.closest("[data-id]"); if(!row) return;
            event.preventDefault(); event.stopImmediatePropagation();
            const select=document.getElementById("receive-purchase");
            if(select){ select.value=row.dataset.id; select.scrollIntoView({behavior:"smooth",block:"center"}); select.focus(); }
            return;
        }
        const reverseBtn=event.target.closest("[data-reverse-tx]");
        if(reverseBtn){
            event.preventDefault(); event.stopImmediatePropagation();
            const reason=window.prompt("Why is this being reversed? (required - it is saved in the audit history)");
            if(!reason||!reason.trim()) return;
            try { await opPost(`/transactions/${encodeURIComponent(reverseBtn.dataset.reverseTx)}/reverse`,{reason:reason.trim()}); await loadAllOperations(); showToast("Reversed. The original entry is kept for auditing.","success"); }
            catch(error){ if(error.message!=="Session expired") showToast(error.message||explainConnectionError(error,"reverse this entry")); }
            return;
        }

        for(const [attr,path] of Object.entries(removeMap)){
            const btn=event.target.closest(`[${attr}]`); if(!btn) continue;
            const row=btn.closest("[data-id]"); if(!row) return;
            event.preventDefault(); event.stopImmediatePropagation();
            try { await opDelete(path+encodeURIComponent(row.dataset.id)); await loadAllOperations(); showToast(path.startsWith("/livestock/batches/")?"Batch archived; history retained.":path.startsWith("/crops/plantings/")?"Planting archived; history retained.":"Record removed.","success"); }
            catch(error){ if(error.message!=="Session expired") showToast(explainConnectionError(error,"remove this record")); }
            return;
        }

        const cycle=event.target.closest("[data-cycle-status]");
        if(cycle){
            const row=cycle.closest("[data-id]"); if(!row) return;
            const id=String(row.dataset.id);
            let path=null; let current=null;
            if(FIELDS.some(x=>String(x.id)===id)){ path=`/fields/${id}/status`; current=FIELDS.find(x=>String(x.id)===id); }
            else if(PLANTING.some(x=>String(x.id)===id)){ path=`/crops/plantings/${id}/stage`; current=PLANTING.find(x=>String(x.id)===id); }
            else if(LIVESTOCK.some(x=>String(x.id)===id)){ path=`/livestock/batches/${id}/status`; current=LIVESTOCK.find(x=>String(x.id)===id); }
            else if(VAX.some(x=>String(x.id)===id)){ path=`/livestock/vaccinations/${id}/status`; current=VAX.find(x=>String(x.id)===id); }
            if(path && current){
                event.preventDefault(); event.stopImmediatePropagation();
                const next=current.status==="Scheduled"?"Due":nextStatus(current.status);
                try { await opPut(path,{status:next}); await loadAllOperations(); showToast("Status updated.","success"); }
                catch(error){ if(error.message!=="Session expired") showToast(explainConnectionError(error,"update the status")); }
                return;
            }
        }

        const qty=event.target.closest("[data-qty-delta]");
        if(qty){
            const row=qty.closest("[data-id]"); if(!row) return;
            event.preventDefault(); event.stopImmediatePropagation();
            const stock=STOCK.find(x=>String(x.id)===String(row.dataset.id));
            if(!stock) return;
            const step=stock.qty>=100?10:(stock.qty>=20?5:1);
            try { await opPut(`/inventory/items/${row.dataset.id}/quantity`,{delta:Number(qty.dataset.qtyDelta)*step}); await loadInventoryOperations(); showToast("Stock updated.","success"); }
            catch(error){ if(error.message!=="Session expired") showToast(explainConnectionError(error,"update stock")); }
            return;
        }

        const quick=event.target.closest("[data-quick-complete]");
        if(quick){
            const row=quick.closest("[data-id]"); if(!row) return;
            event.preventDefault(); event.stopImmediatePropagation();
            try { await opPut(`/tasks/${row.dataset.id}/status`,{status:"Completed"}); await loadTaskOperations(); showToast("Task completed.","success"); }
            catch(error){ if(error.message!=="Session expired") showToast(explainConnectionError(error,"complete the task")); }
            return;
        }
    }, true);

    document.addEventListener("change", async event => {
        const stage=event.target.closest("[data-advance-stage]");
        if(stage){
            const row=stage.closest("[data-id]"); if(!row) return;
            event.preventDefault(); event.stopImmediatePropagation();
            try { await opPut(`/crops/plantings/${row.dataset.id}/stage`,{stage:stage.value}); await loadCropOperations(); showToast("Growth stage updated.","success"); }
            catch(error){ if(error.message!=="Session expired") showToast(explainConnectionError(error,"update the growth stage")); }
            return;
        }
        const task=event.target.closest("[data-task-status]");
        if(task){
            const row=task.closest("[data-id]"); if(!row) return;
            event.preventDefault(); event.stopImmediatePropagation();
            try { await opPut(`/tasks/${row.dataset.id}/status`,{status:task.value}); await loadTaskOperations(); showToast("Task status updated.","success"); }
            catch(error){ if(error.message!=="Session expired") showToast(explainConnectionError(error,"update the task")); }
            return;
        }
        const cycle=event.target.closest("[data-cycle-status]");
        if(cycle){
            const row=cycle.closest("[data-id]"); if(!row) return;
            const id=String(row.dataset.id);
            if(PLANTING.some(x=>String(x.id)===id)){
                const p=PLANTING.find(x=>String(x.id)===id); const next=nextStatus(p.status);
                event.preventDefault(); event.stopImmediatePropagation();
                try { await opPut(`/crops/plantings/${id}/stage`,{status:next}); await loadCropOperations(); }
                catch(error){ if(error.message!=="Session expired") showToast(explainConnectionError(error,"update the crop status")); }
            } else if(LIVESTOCK.some(x=>String(x.id)===id)){
                const l=LIVESTOCK.find(x=>String(x.id)===id); const next=nextStatus(l.status);
                event.preventDefault(); event.stopImmediatePropagation();
                try { await opPut(`/livestock/batches/${id}/status`,{status:next}); await loadLivestockOperations(); }
                catch(error){ if(error.message!=="Session expired") showToast(explainConnectionError(error,"update livestock status")); }
            } else if(VAX.some(x=>String(x.id)===id)){
                const v=VAX.find(x=>String(x.id)===id); const next=v.status==="Scheduled"?"Due":"Scheduled";
                event.preventDefault(); event.stopImmediatePropagation();
                try { await opPut(`/livestock/vaccinations/${id}/status`,{status:next}); await loadLivestockOperations(); }
                catch(error){ if(error.message!=="Session expired") showToast(explainConnectionError(error,"update vaccination status")); }
            }
        }
    }, true);
}

document.addEventListener("DOMContentLoaded", () => {
    initRealOperationForms();
    setCropDateDefaults();
    loadAllOperations();
});

initRolePermissionManagement();
loadRolePermissions();
