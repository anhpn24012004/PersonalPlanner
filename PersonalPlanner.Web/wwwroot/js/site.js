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
            error.fields = data?.errors;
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

let inlineValidationId = 0;
function showFieldError(field, message) {
    const ids = (field.getAttribute("aria-describedby") || "").split(/\s+/).filter(Boolean);
    let error = ids.map(id => document.getElementById(id)).find(node => node?.hasAttribute("data-inline-validation"));
    if (!error) {
        if (!message) return;
        error = document.createElement("span");
        error.id = "inline-validation-" + ++inlineValidationId;
        error.className = "field-validation-error";
        error.setAttribute("role", "alert");
        error.setAttribute("data-inline-validation", "");
        const group = field.closest(".password-field");
        (group || field).after(error);
        field.setAttribute("aria-describedby", [...ids, error.id].join(" "));
    }
    if (message) {
        error.textContent = message;
        error.hidden = false;
        field.setAttribute("aria-invalid", "true");
    } else {
        error.hidden = true;
        error.textContent = "";
        field.removeAttribute("aria-invalid");
        field.classList.remove("input-validation-error");
    }
}

function nativeFieldError(field) {
    const failure = field.validity;
    if (failure.valueMissing) return field.type === "file" ? "Vui lòng chọn tệp."
        : field.type === "checkbox" ? "Vui lòng chọn mục này." : "Vui lòng điền trường này.";
    if (failure.typeMismatch && field.type === "email") return "Nhập địa chỉ email hợp lệ.";
    if (failure.badInput) return "Nhập giá trị hợp lệ.";
    if (failure.tooShort) return "Nhập ít nhất " + field.minLength + " ký tự.";
    if (failure.tooLong) return "Nhập tối đa " + field.maxLength + " ký tự.";
    if (failure.rangeUnderflow) return "Giá trị tối thiểu là " + field.min + ".";
    if (failure.rangeOverflow) return "Giá trị tối đa là " + field.max + ".";
    return "Giá trị không hợp lệ.";
}

const invalidForms = new WeakSet();
document.addEventListener("invalid", event => {
    const field = event.target;
    if (!field.form) return;
    event.preventDefault();
    showFieldError(field, nativeFieldError(field));
    if (invalidForms.has(field.form)) return;
    invalidForms.add(field.form);
    queueMicrotask(() => {
        invalidForms.delete(field.form);
        const details = field.closest("details");
        if (details) details.open = true;
        field.focus();
    });
}, true);

for (const eventName of ["input", "change"]) document.addEventListener(eventName, event => {
    if (event.target.matches("[aria-invalid=true]"))
        showFieldError(event.target, event.target.validity.valid ? "" : nativeFieldError(event.target));
});

Planner.showFieldErrors = (form, error) => {
    let displayed = false;
    for (const [name, messages] of Object.entries(error.fields || {})) {
        const field = [...form.elements].find(input => input.name?.toLowerCase() === name.toLowerCase());
        if (!field || field.type === "hidden") continue;
        showFieldError(field, messages.join(" "));
        displayed = true;
    }
    return displayed;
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
const taskBadges = document.querySelectorAll("[data-state-label][data-task-state]");
const serverNow = Date.parse(document.body.dataset.serverNow);
const timeOffset = Number.isFinite(serverNow) ? serverNow - Date.now() : 0;

function updateTaskBadge(badge, now) {
    const stored = badge.dataset.taskState;
    let state = stored;
    let text = badge.dataset.taskTitle;
    if (["pending", "active", "paused"].includes(stored) && now >= Date.parse(badge.dataset.taskEnd)) {
        state = "overdue";
        text = "Quá hạn";
    } else if (stored === "pending" && now >= Date.parse(badge.dataset.taskStart)) {
        state = "due";
        text = "Đến giờ thực hiện";
    }
    if (badge.textContent !== text) {
        badge.className = "status-pill " + state;
        badge.textContent = text;
    }
}

if (clock || countdowns.length || taskBadges.length) {
    const format = new Intl.DateTimeFormat("vi-VN", { timeZone: Planner.zone, hour: "2-digit", minute: "2-digit", second: "2-digit" });
    const tick = () => {
        const now = Date.now() + timeOffset;
        if (clock) clock.textContent = format.format(now);
        countdowns.forEach(node => {
            const remain = Math.ceil((Date.parse(node.dataset.countdown) - now) / 60000);
            node.textContent = remain <= 0 ? "Đã đến giờ bắt đầu" : remain >= 60
                ? "Còn " + Math.floor(remain / 60) + " giờ " + (remain % 60) + " phút"
                : "Còn " + remain + " phút";
        });
        taskBadges.forEach(badge => updateTaskBadge(badge, now));
    };
    tick();
    setInterval(tick, 1000);
}
const notifications = document.querySelector("[data-notifications]");
const noticePanel = document.querySelector("[data-notice-panel]");
if (notifications && noticePanel) {
    const refreshNotices = async () => {
        const { count, rows } = await Planner.fetch("/notifications");
        const badge = notifications.querySelector("[data-unread]");
        badge.hidden = count === 0;
        badge.textContent = count > 99 ? "99+" : count;
        notifications.setAttribute("aria-label", "Thông báo, " + count + " chưa đọc");
        noticePanel.replaceChildren();
        if (!rows.length) noticePanel.append("Bạn không có thông báo mới.");
        else {
            for (const row of rows) {
                const line = document.createElement("div");
                line.className = "notice-line";
                const link = document.createElement("a");
                link.href = row.link;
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
        const center = document.createElement("a");
        center.href = "/notifications/center";
        center.className = "btn btn-sm btn-outline-secondary mt-2";
        center.textContent = "Tất cả thông báo";
        noticePanel.append(center);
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
    document.addEventListener("visibilitychange", poll);
    let live;
    let livePing;
    const connectNotices = () => {
        if (document.hidden || (live && live.readyState < 2)) return;
        const address = new URL("/notifications/live", window.location.href);
        address.protocol = address.protocol === "https:" ? "wss:" : "ws:";
        live = new WebSocket(address);
        const separator = String.fromCharCode(30);
        live.addEventListener("open", () => {
            live.send(JSON.stringify({ protocol: "json", version: 1 }) + separator);
            livePing = setInterval(() => live.readyState === WebSocket.OPEN && live.send('{"type":6}' + separator), 15000);
        });
        live.addEventListener("message", event => {
            for (const record of event.data.split(separator).filter(Boolean)) {
                const message = JSON.parse(record);
                if (message.target === "Notification") poll();
            }
        });
        live.addEventListener("close", () => clearInterval(livePing));
    };
    if ("WebSocket" in window) {
        connectNotices();
        setInterval(connectNotices, 60000);
        document.addEventListener("visibilitychange", connectNotices);
    }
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
                label.dataset.taskState = done ? "completed" : "pending";
                label.dataset.taskTitle = done ? "Hoàn thành" : "Chưa bắt đầu";
                updateTaskBadge(label, Date.now() + timeOffset);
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
let taskDetailsRequest;
Planner.openTask = async url => {
    if (!taskDrawer || typeof taskDrawer.showModal !== "function") { location.assign(url); return; }
    taskDetailsRequest?.abort();
    const request = new AbortController();
    taskDetailsRequest = request;
    const panelUrl = new URL(url, location.href);
    panelUrl.searchParams.set("panel", "true");
    const main = taskDrawer.querySelector("[data-task-drawer-content]");
    const skeleton = document.createElement("div");
    skeleton.className = "skeleton";
    skeleton.setAttribute("aria-label", "Đang tải chi tiết");
    main.replaceChildren(skeleton);
    main.setAttribute("aria-busy", "true");
    if (!taskDrawer.open) taskDrawer.showModal();
    try {
        const response = await fetch(panelUrl, { credentials: "same-origin", redirect: "error", signal: request.signal });
        if (!response.ok) throw new Error("Không mở được công việc.");
        const html = new DOMParser().parseFromString(await response.text(), "text/html");
        const content = html.querySelector("#task-detail-content");
        if (!content) throw new Error("Không mở được chi tiết công việc.");
        if (request.signal.aborted) return;
        main.replaceChildren(content);
        showAttachmentPickers(main);
        if (window.hljs) main.querySelectorAll("pre code").forEach(code => hljs.highlightElement(code));
    } catch (error) {
        if (request.signal.aborted) return;
        main.textContent = error.message;
        const link = document.createElement("a");
        link.href = url;
        link.textContent = "Mở trang chi tiết";
        main.append(" ", link);
    } finally {
        if (taskDetailsRequest === request) {
            main.removeAttribute("aria-busy");
            taskDetailsRequest = null;
        }
    }
};
document.addEventListener("click", event => {
    const link = event.target.closest("[data-task-panel]");
    if (!link || event.defaultPrevented || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    void Planner.openTask(link.href);
});
taskDrawer?.addEventListener("click", event => { if (event.target === taskDrawer) taskDrawer.close(); });
taskDrawer?.addEventListener("close", () => { if (!taskDrawer.open) taskDetailsRequest?.abort(); });

function showAttachmentPickers(container) {
    container.querySelectorAll("[data-photo-pickers]").forEach(pickers => { pickers.hidden = false; });
    container.querySelectorAll("details:has(.field-validation-error:not([hidden]))").forEach(details => { details.open = true; });
}

showAttachmentPickers(document);
const attachmentSelections = new WeakMap();

function renderAttachmentSelection(form, selected) {
    const queue = form.querySelector("[data-attachment-queue]");
    const status = form.querySelector("[data-attachment-status]");
    const field = form.querySelector('[data-attachment-source="file"]');
    queue.replaceChildren();
    for (const selection of selected) {
        const row = document.createElement("li");
        row.className = "d-flex align-items-center justify-content-between gap-2 py-1";
        const name = document.createElement("span");
        name.className = "small text-break";
        name.textContent = selection.file.name;
        const remove = document.createElement("button");
        remove.type = "button";
        remove.className = "btn btn-sm btn-outline-secondary flex-shrink-0";
        remove.setAttribute("aria-label", "Bỏ " + selection.file.name);
        remove.textContent = "Bỏ";
        remove.addEventListener("click", () => {
            const index = selected.indexOf(selection);
            showFieldError(field, "");
            const remaining = selected.filter(entry => entry !== selection);
            attachmentSelections.set(form, remaining);
            renderAttachmentSelection(form, remaining);
            const nextRemove = queue.querySelectorAll("button")[Math.min(index, remaining.length - 1)];
            (nextRemove ?? field).focus();
        });
        row.append(name, remove);
        queue.append(row);
    }
    queue.hidden = selected.length === 0;
    status.textContent = selected.length ? "Đã chọn " + selected.length + " tệp." : "";
}

document.addEventListener("click", event => {
    const button = event.target.closest("[data-pick-attachment]");
    if (!button) return;
    button.form.querySelector('[data-attachment-source="' + button.dataset.pickAttachment + '"]').click();
});

document.addEventListener("change", event => {
    const source = event.target.closest("[data-attachment-source]");
    if (!source?.files.length) return;
    const form = source.form;
    const selections = attachmentSelections.get(form) ?? [];
    const field = form.querySelector('[data-attachment-source="file"]');
    const capacity = Number(form.dataset.attachmentRemaining);
    const picked = Array.from(source.files, file => ({
        file,
        photo: source !== field || file.type.startsWith("image/")
    }));
    source.value = "";
    if (selections.length + picked.length > capacity) {
        showFieldError(field, "Bạn có thể chọn tối đa " + capacity + " tệp. Hãy bớt tệp rồi chọn lại.");
        return;
    }
    showFieldError(field, "");
    const selected = [...selections, ...picked];
    attachmentSelections.set(form, selected);
    renderAttachmentSelection(form, selected);
});

async function resizeAttachmentImage(file, maxBytes) {
    if (file.size > 24 * 1024 * 1024) throw new Error("Ảnh quá lớn. Hãy chọn ảnh nhỏ hơn hoặc giảm độ phân giải.");
    let image;
    try {
        if ("createImageBitmap" in window) image = await createImageBitmap(file).catch(() => null);
        if (!image) {
            const dataUrl = await new Promise((resolve, reject) => {
                const reader = new FileReader();
                reader.onload = () => resolve(reader.result);
                reader.onerror = reject;
                reader.readAsDataURL(file);
            });
            image = new Image();
            image.src = dataUrl;
            await image.decode();
        }
    } catch {
        throw new Error("Trình duyệt chưa đọc được ảnh này. Hãy chọn hoặc chuyển ảnh sang JPG, PNG hoặc WebP.");
    }
    try {
        const canvas = document.createElement("canvas");
        const draw = canvas.getContext("2d", { alpha: false });
        if (!draw) throw new Error("Trình duyệt chưa thể giảm dung lượng ảnh. Hãy chọn ảnh dưới 2 MB.");
        const width = image.width;
        const height = image.height;
        for (const maxSide of [1600, 1000]) {
            const scale = Math.min(1, maxSide / Math.max(width, height));
            canvas.width = Math.max(1, Math.round(width * scale));
            canvas.height = Math.max(1, Math.round(height * scale));
            draw.fillStyle = "#fff";
            draw.fillRect(0, 0, canvas.width, canvas.height);
            draw.drawImage(image, 0, 0, canvas.width, canvas.height);
            const jpeg = await new Promise(resolve => canvas.toBlob(resolve, "image/jpeg", 0.82));
            if (jpeg && jpeg.size <= maxBytes) {
                const name = file.name.replace(/\.[^.]+$/, "").slice(0, 140) || "anh-dinh-kem";
                return new File([jpeg], name + ".jpg", { type: "image/jpeg" });
            }
        }
        throw new Error("Ảnh vẫn vượt quá 2 MB. Hãy chọn ảnh nhỏ hơn.");
    } finally {
        image.close?.();
    }
}

document.addEventListener("submit", async event => {
    const form = event.target.closest("[data-attachment-form]");
    if (!form || event.defaultPrevented) return;
    event.preventDefault();
    if (form.getAttribute("aria-busy") === "true") return;
    const status = form.querySelector("[data-attachment-status]");
    const field = form.querySelector('[data-attachment-source="file"]');
    const selected = attachmentSelections.get(form) ?? [];
    if (selected.length === 0) {
        showFieldError(field, "Chọn ảnh hoặc tệp để đính kèm.");
        return;
    }
    showFieldError(field, "");
    const controls = [...form.querySelectorAll("button, input[type=file]")];
    form.setAttribute("aria-busy", "true");
    controls.forEach(control => { control.disabled = true; });
    try {
        const maxBytes = Number(form.dataset.maxBytes);
        const upload = new FormData();
        for (const selection of selected) {
            let file = selection.file;
            if (selection.photo && (file.size > maxBytes || !/\.(jpe?g|png|webp)$/i.test(file.name))) {
                status.textContent = "Đang chuẩn bị ảnh " + file.name + "…";
                try {
                    file = await resizeAttachmentImage(file, maxBytes);
                } catch (error) {
                    throw new Error("«" + file.name + "» · " + error.message);
                }
            }
            if (!file.size) throw new Error("«" + file.name + "» là tệp rỗng.");
            if (file.size > maxBytes) throw new Error("«" + file.name + "» vượt quá 2 MB.");
            upload.append("file", file, file.name);
        }
        status.textContent = "Đang đính kèm " + selected.length + " tệp…";
        await Planner.fetch(form.action, { method: "POST", body: upload, multipart: true });
        if (!form.isConnected) return;
        if (taskDrawer?.contains(form)) {
            if (taskDrawer.open) await Planner.openTask(form.dataset.detailUrl);
            Planner.toast("Đã lưu " + selected.length + " tệp đính kèm.");
        } else location.reload();
    } catch (error) {
        status.textContent = "Đã chọn " + selected.length + " tệp.";
        showFieldError(field, error.message);
    } finally {
        form.removeAttribute("aria-busy");
        controls.forEach(control => { control.disabled = false; });
    }
});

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
function bindRating(input) {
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
}
document.querySelectorAll("[data-rating]").forEach(bindRating);
const journalRatings = document.querySelector("[data-journal-ratings]");
if (journalRatings) {
    const add = journalRatings.querySelector("[data-journal-add]");
    const picker = journalRatings.querySelector("[data-journal-category]");
    add?.addEventListener("click", () => {
        const option = picker.selectedOptions[0];
        if (!option) return;
        const fragment = journalRatings.querySelector("[data-journal-rating-template]").content.cloneNode(true);
        const slider = fragment.querySelector("[data-rating]");
        const label = fragment.querySelector("label");
        slider.id = "score-" + option.value;
        slider.name = "Scores[" + option.value + "]";
        label.htmlFor = slider.id;
        label.textContent = option.textContent;
        journalRatings.querySelector("[data-journal-rating-list]").append(fragment);
        journalRatings.querySelector("[data-rating-empty]").hidden = true;
        journalRatings.querySelector("[data-rating-summary]").hidden = false;
        option.remove();
        if (!picker.options.length) {
            picker.disabled = true;
            add.disabled = true;
        }
        bindRating(slider);
        slider.focus();
    });
}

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
        if (!Planner.showFieldErrors(form, error)) errorBox.textContent = error.message;
        form.removeAttribute("aria-busy");
        button.innerHTML = old;
        button.disabled = false;
    }
});
