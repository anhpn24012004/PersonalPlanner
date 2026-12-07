"use strict";

const Planner = {
    token: document.querySelector('meta[name="csrf-token"]')?.content,
    zone: document.body.dataset.zone || "Asia/Ho_Chi_Minh",
    async fetch(url, { method = "GET", body, multipart = false, jsonBody = false } = {}) {
        const headers = { Accept: "application/json" };
        if (method !== "GET") headers["X-CSRF-TOKEN"] = this.token;
        const options = { method, credentials: "same-origin", headers, redirect: "error" };
        if (body) {
            if (multipart) options.body = body;
            else if (jsonBody) {
                headers["Content-Type"] = "application/json";
                options.body = JSON.stringify(body);
            } else {
                headers["Content-Type"] = "application/x-www-form-urlencoded;charset=UTF-8";
                options.body = new URLSearchParams(Object.entries(body));
            }
        }
        const response = await fetch(url, options);
        if (response.status === 204) return null;
        const json = response.headers.get("content-type")?.includes("json");
        const data = json ? await response.json() : null;
        if (!response.ok) {
            const error = new Error(data?.detail || Object.values(data?.errors || {}).flat()[0] || "Không thể hoàn tất thao tác.");
            error.status = response.status;
            throw error;
        }
        return data;
    },
    toast(message, error = false) {
        const area = document.querySelector("#toast-area");
        if (!area) return;
        const notice = document.createElement("div");
        notice.className = "planner-toast " + (error ? "danger" : "success");
        notice.setAttribute("role", error ? "alert" : "status");
        const icon = document.createElement("i");
        icon.className = "bi " + (error ? "bi-exclamation-circle" : "bi-check-circle");
        const span = document.createElement("span");
        span.textContent = message;
        const close = document.createElement("button");
        close.type = "button";
        close.textContent = "×";
        close.setAttribute("aria-label", "Đóng");
        close.addEventListener("click", () => notice.remove());
        notice.append(icon, span, close);
        area.append(notice);
        setTimeout(() => notice.remove(), 5500);
    },
    async confirm(text) {
        if (!window.Swal || document.querySelector("dialog[open]")) return window.confirm(text);
        const result = await Swal.fire({
            text, icon: "question", showCancelButton: true, confirmButtonText: "Xác nhận", cancelButtonText: "Hủy",
            confirmButtonColor: "#6247e5", background: getComputedStyle(document.body).getPropertyValue("--surface"),
            color: getComputedStyle(document.body).getPropertyValue("--text")
        });
        return result.isConfirmed;
    }
};

const navScreen = window.matchMedia("(max-width: 999px)");
const navToggle = document.querySelector('[aria-controls="sidebar"]');
function syncMenu() {
    const body = document.body;
    const open = navScreen.matches ? body.classList.contains("nav-open") : !body.classList.contains("nav-collapsed");
    navToggle?.setAttribute("aria-expanded", String(open));
}
document.querySelectorAll("[data-sidebar]").forEach(control => control.addEventListener("click", () => {
    document.body.classList.toggle(navScreen.matches ? "nav-open" : "nav-collapsed");
    syncMenu();
}));
navScreen.addEventListener("change", () => {
    document.body.classList.remove("nav-open");
    syncMenu();
});
syncMenu();
document.addEventListener("keydown", event => {
    if (event.key === "Escape") {
        document.body.classList.remove("nav-open");
        syncMenu();
        const panel = document.querySelector("[data-notice-panel]");
        if (panel) panel.hidden = true;
        document.querySelector("[data-notifications]")?.setAttribute("aria-expanded", "false");
    }
});
document.querySelectorAll("[data-auto-submit]").forEach(control => control.addEventListener("change", () => control.form.requestSubmit()));
document.querySelectorAll("[data-password]").forEach(control => control.addEventListener("click", () => {
    const secret = control.parentElement.querySelector("input");
    const show = secret.type === "password";
    secret.type = show ? "text" : "password";
    control.setAttribute("aria-label", show ? "Ẩn mật khẩu" : "Hiện mật khẩu");
    control.querySelector("i").className = "bi " + (show ? "bi-eye-slash" : "bi-eye");
}));
document.querySelectorAll("[data-close-toast]").forEach(control => control.addEventListener("click", () => control.closest(".planner-toast").remove()));
document.addEventListener("submit", async event => {
    const form = event.target;
    if (!form.matches("form[data-confirm]") || form.dataset.confirmed) return;
    event.preventDefault();
    const submitter = event.submitter;
    if (await Planner.confirm(form.dataset.confirm)) {
        form.dataset.confirmed = "true";
        form.requestSubmit(submitter);
        delete form.dataset.confirmed;
    }
});
document.querySelector("[data-theme]")?.addEventListener("click", async () => {
    const root = document.documentElement;
    const dark = root.dataset.bsTheme !== "dark";
    try {
        await Planner.fetch("/profile/theme", { method: "POST", body: { dark } });
        root.dataset.bsTheme = dark ? "dark" : "light";
        document.dispatchEvent(new Event("planner:theme"));
    } catch (error) { Planner.toast(error.message, true); }
});
document.addEventListener("click", async event => {
    const control = event.target.closest("[data-copy-code]");
    if (!control) return;
    const code = control.closest(".code-box").querySelector("code");
    try { await navigator.clipboard.writeText(code.textContent); Planner.toast("Đã sao chép."); }
    catch { Planner.toast("Không thể ghi vào bộ nhớ tạm.", true); }
});
if (window.hljs) {
    document.querySelectorAll("pre code").forEach(code => window.hljs.highlightElement(code));
}

const clock = document.querySelector("[data-clock]");
const countdowns = document.querySelectorAll("[data-countdown]");
if (clock || countdowns.length) {
    const format = new Intl.DateTimeFormat("vi-VN", { timeZone: Planner.zone, hour: "2-digit", minute: "2-digit", second: "2-digit" });
    const tick = () => {
        if (clock) clock.textContent = format.format(new Date());
        countdowns.forEach(node => {
            const remain = Math.ceil((Date.parse(node.dataset.countdown) - Date.now()) / 60000);
            node.textContent = remain <= 0 ? "Đã đến giờ bắt đầu" : remain >= 60
                ? "Còn " + Math.floor(remain / 60) + " giờ " + (remain % 60) + " phút"
                : "Còn " + remain + " phút";
        });
    };
    tick();
    setInterval(tick, 1000);
}
const notifications = document.querySelector("[data-notifications]");
const noticePanel = document.querySelector("[data-notice-panel]");
if (notifications && noticePanel) {
    const refreshNotices = async () => {
        const rows = await Planner.fetch("/notifications");
        notifications.querySelector("[data-unread]").hidden = rows.length === 0;
        if (!rows.length) noticePanel.textContent = "Bạn không có nhắc việc mới.";
        else {
            noticePanel.replaceChildren();
            for (const row of rows) {
                const line = document.createElement("div");
                line.className = "notice-line";
                const link = document.createElement("a");
                link.href = "/schedule/details/" + encodeURIComponent(row.id);
                link.textContent = row.title;
                const button = document.createElement("button");
                button.className = "btn btn-sm btn-outline-secondary";
                button.type = "button";
                button.textContent = "Đã đọc";
                button.addEventListener("click", async () => {
                    try {
                        await Planner.fetch("/notifications/dismiss/" + row.id, { method: "POST" });
                        await refreshNotices();
                    } catch (error) { Planner.toast(error.message, true); }
                });
                line.append(link, button);
                noticePanel.append(line);
            }
        }
    };
    notifications.addEventListener("click", async () => {
        noticePanel.hidden = !noticePanel.hidden;
        notifications.setAttribute("aria-expanded", String(!noticePanel.hidden));
        if (!noticePanel.hidden) {
            noticePanel.textContent = "Đang tải…";
            try { await refreshNotices(); } catch (error) { noticePanel.textContent = error.message; }
        }
    });
    const poll = () => { if (!document.hidden) refreshNotices().catch(() => {}); };
    poll();
    setInterval(poll, 60000);
}
document.addEventListener("change", async event => {
    const control = event.target;
    if (!control.matches("[data-task-status],[data-check-id]")) return;
    const done = control.checked;
    control.disabled = true;
    try {
        if (control.dataset.taskStatus) {
            await Planner.fetch("/schedule/status/" + control.dataset.taskStatus, { method: "POST", body: { state: done ? "Completed" : "Pending" } });
            for (const checkbox of document.querySelectorAll('[data-task-status="' + control.dataset.taskStatus + '"]')) {
                checkbox.checked = done;
                const label = checkbox.closest(".task-row")?.querySelector("[data-state-label]");
                if (!label) continue;
                label.textContent = done ? "Hoàn thành" : "Chưa bắt đầu";
                label.className = "status-pill " + (done ? "completed" : "pending");
            }
        } else {
            const result = await Planner.fetch("/schedule/check/" + control.dataset.checkId, { method: "POST", body: { done } });
            const progress = document.querySelector("[data-check-progress]");
            if (progress) progress.value = result.progress;
            const label = document.querySelector("[data-check-label]");
            if (label) label.textContent = result.progress + "% hoàn thành";
        }
    } catch (error) {
        control.checked = !done;
        Planner.toast(error.message, true);
    } finally { control.disabled = false; }
});

const taskDrawer = document.querySelector("[data-task-drawer]");
Planner.openTask = async url => {
    if (!taskDrawer || typeof taskDrawer.showModal !== "function") { location.assign(url); return; }
    const main = taskDrawer.querySelector("[data-task-drawer-content]");
    const skeleton = document.createElement("div");
    skeleton.className = "skeleton";
    skeleton.setAttribute("aria-label", "Đang tải chi tiết");
    main.replaceChildren(skeleton);
    main.setAttribute("aria-busy", "true");
    if (!taskDrawer.open) taskDrawer.showModal();
    try {
        const response = await fetch(url, { credentials: "same-origin", redirect: "error" });
        if (!response.ok) throw new Error("Không mở được công việc.");
        const html = new DOMParser().parseFromString(await response.text(), "text/html");
        const content = html.querySelector("#task-detail-content");
        if (!content) throw new Error("Không mở được chi tiết công việc.");
        main.replaceChildren(content);
        if (window.hljs) main.querySelectorAll("pre code").forEach(code => hljs.highlightElement(code));
    } catch (error) {
        main.textContent = error.message;
        const link = document.createElement("a");
        link.href = url;
        link.textContent = "Mở trang chi tiết";
        main.append(" ", link);
    } finally { main.removeAttribute("aria-busy"); }
};
document.addEventListener("click", event => {
    const link = event.target.closest("[data-task-panel]");
    if (!link || event.defaultPrevented || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    void Planner.openTask(link.href);
});
taskDrawer?.addEventListener("click", event => { if (event.target === taskDrawer) taskDrawer.close(); });

const start = document.querySelector("[data-duration-start]");
const end = document.querySelector("[data-duration-end]");
const duration = document.querySelector("[data-duration-output]");
if (start && end && duration) {
    const update = () => {
        const minutes = Math.round((Date.parse(end.value + "Z") - Date.parse(start.value + "Z")) / 60000);
        duration.textContent = minutes > 0 ? "Thời lượng dự kiến: " + minutes + " phút" : "";
    };
    start.addEventListener("input", update);
    end.addEventListener("input", update);
    update();
}
document.querySelectorAll("[data-rating]").forEach(input => {
    const update = () => {
        input.parentElement.querySelector("output").value = input.value;
        const group = input.closest("[data-rating-group]");
        if (!group) return;
        const values = [...group.querySelectorAll("[data-rating]")].map(x => Number(x.value));
        group.querySelector("[data-rating-average]").textContent =
            (values.reduce((a, b) => a + b, 0) / values.length).toLocaleString("vi-VN", { maximumFractionDigits: 1 }) + "/10";
    };
    input.addEventListener("input", update);
    update();
});

const promptField = document.querySelector("[data-prompt]");
const promptDate = document.querySelector("[data-prompt-date]");
document.querySelector("[data-sample-prompt]")?.addEventListener("click", () => {
    promptDate.value = "2026-12-07";
    promptField.value = "Lên lịch học cho người mới bắt đầu. IELTS 180 phút chia 2 ca, SQL 120 phút, C# .NET 180 phút chia 2 ca và OOP 60 phút. Thức dậy lúc 07:00, ngủ lúc 23:00. Có giờ ăn, nghỉ trưa, giải lao và giải trí. Chia ca theo chủ đề, thêm lý thuyết, ví dụ, mã mẫu, bài tập và checklist.";
    promptField.focus();
});
document.querySelectorAll("[data-reuse-prompt]").forEach(button => button.addEventListener("click", () => {
    promptField.value = button.dataset.reusePrompt;
    promptDate.value = button.dataset.reuseDate;
    promptField.focus();
}));
document.querySelector("[data-ai-generate]")?.addEventListener("submit", async event => {
    event.preventDefault();
    const form = event.currentTarget;
    const button = form.querySelector("button[type=submit],button:not([type])");
    const errorBox = form.querySelector("[data-ai-error]");
    const old = button.innerHTML;
    button.disabled = true;
    button.textContent = "Đang tạo bản nháp…";
    form.setAttribute("aria-busy", "true");
    errorBox.textContent = "";
    try {
        const result = await Planner.fetch(form.dataset.aiGenerate, { method: "POST", body: new FormData(form), multipart: true });
        if (!result?.url?.startsWith("/ai/draft/")) throw new Error("Không tìm thấy bản nháp.");
        location.assign(result.url);
    } catch (error) {
        errorBox.textContent = error.message;
        form.removeAttribute("aria-busy");
        button.innerHTML = old;
        button.disabled = false;
    }
});
