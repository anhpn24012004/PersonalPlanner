"use strict";

const focusPane = document.querySelector("[data-focus]");
if (focusPane) {
    const form = focusPane.querySelector("[data-focus-form]");
    const display = focusPane.querySelector("[data-focus-time]");
    const phase = focusPane.querySelector("[data-focus-status]");
    const ring = focusPane.querySelector("[data-focus-ring]");
    const startButton = focusPane.querySelector("[data-focus-start]");
    const history = focusPane.querySelector("[data-focus-history]");
    const schedule = form.elements.scheduleItemId;
    const timerInputs = [form.elements.mode, form.elements.minutes, form.elements.breakMinutes, schedule];
    const availability = focusPane.querySelector("[data-focus-availability]");
    const buttons = [...focusPane.querySelectorAll("[data-focus-command]")];
    let running = null;
    let clockOffset = Date.parse(focusPane.dataset.focusServerNow) - Date.now();
    let initializing = true;
    let pending = false;
    let refreshPending = false;
    let automaticStopFailed = false;
    let breakAt = null;
    let breakDuration = 0;
    let audio;
    const breakKey = "planner.focus.break." + focusPane.dataset.focusOwner;
    try {
        const saved = JSON.parse(sessionStorage.getItem(breakKey));
        if (saved?.at > Date.now() && saved?.duration > 0) {
            breakAt = saved.at;
            breakDuration = saved.duration;
        }
    } catch {}
    const rememberBreak = () => {
        try {
            if (breakAt) sessionStorage.setItem(breakKey, JSON.stringify({ at: breakAt, duration: breakDuration }));
            else sessionStorage.removeItem(breakKey);
        } catch {}
    };
    const modeSeconds = () => ({ Pomodoro: 1500, "Deep Work": 3000, "Study Session": 5400 }[form.elements.mode.value]
        ?? Number(form.elements.minutes.value) * 60);
    const format = seconds => String(Math.floor(seconds / 60)).padStart(2, "0") + ":" + String(seconds % 60).padStart(2, "0");
    async function prepareAudio() {
        if (!window.AudioContext) return;
        audio ??= new AudioContext();
        if (audio.state === "suspended") await audio.resume();
    }
    function alertUser(text) {
        if (audio?.state === "running") {
            const note = audio.createOscillator();
            const gain = audio.createGain();
            note.frequency.value = 620;
            gain.gain.value = .15;
            note.connect(gain).connect(audio.destination);
            note.start();
            note.stop(audio.currentTime + .24);
        }
        if ("Notification" in window && Notification.permission === "granted") new Notification("Focus Timer", { body: text });
        Planner.toast(text);
    }
    function capture(value) {
        running = value;
        automaticStopFailed = false;
        if (value) {
            clockOffset = Date.parse(value.serverNow) - Date.now();
            const selectedId = value.scheduleItemId != null ? String(value.scheduleItemId) : "";
            if (selectedId && ![...schedule.options].some(option => option.value === selectedId)) {
                const option = new Option(value.scheduleTitle || "Công việc đã xóa", selectedId);
                if (value.scheduleEndsAt) option.dataset.end = value.scheduleEndsAt;
                else option.dataset.unavailable = "true";
                schedule.add(option);
            }
            schedule.value = selectedId;
            form.elements.mode.value = value.mode;
            if (value.mode === "Custom") {
                form.elements.minutes.value = value.targetSeconds / 60;
                form.elements.breakMinutes.value = value.breakSeconds / 60;
            }
            breakAt = null;
            rememberBreak();
        }
    }
    async function refreshOptions() {
        if (refreshPending || document.hidden) return;
        refreshPending = true;
        try {
            const result = await Planner.fetch(focusPane.dataset.focusAvailableUrl);
            clockOffset = Date.parse(result.serverNow) - Date.now();
            const selected = schedule.selectedOptions[0];
            schedule.replaceChildren(new Option("Phiên độc lập", ""));
            for (const item of result.items) {
                const option = new Option(item.title, String(item.id));
                option.dataset.end = item.endsAt;
                schedule.add(option);
            }
            if (selected?.value && ![...schedule.options].some(option => option.value === selected.value)) {
                selected.dataset.unavailable = "true";
                schedule.add(selected);
            }
            schedule.value = selected?.value ?? "";
            draw();
        } catch { /* The server still validates the selection when starting. */ }
        finally { refreshPending = false; }
    }
    async function refreshHistory() {
        try {
            const response = await fetch(focusPane.dataset.focusHistoryUrl, { credentials: "same-origin", redirect: "error" });
            if (!response.ok) throw new Error();
            history.innerHTML = await response.text();
        } catch {
            Planner.toast("Phiên đã lưu. Tải lại trang để xem lịch sử mới.");
        }
    }
    async function change(action, finishReason = null) {
        if (!running || pending) return;
        pending = true;
        draw();
        try {
            const value = await Planner.fetch("/focus/" + running.id + "/" + action, { method: "POST" });
            if (action === "stop" || action === "reset") {
                capture(null);
                if (action === "stop") {
                    void refreshHistory();
                    if (finishReason === "timer" && value.breakSeconds > 0) {
                        breakDuration = value.breakSeconds;
                        breakAt = Date.now() + value.breakSeconds * 1000;
                        rememberBreak();
                    }
                    const saved = value.scheduleTitle
                        ? "Đã lưu phiên vào «" + value.scheduleTitle + "»."
                        : (value.scheduleItemId != null ? "Đã lưu phiên. Công việc liên kết đã xóa." : "Đã lưu phiên độc lập.");
                    if (finishReason) alertUser((finishReason === "schedule" ? "Ca đã kết thúc. " : "Đã hết giờ tập trung. ") + saved);
                    else Planner.toast(saved);
                }
            } else capture(value);
        } catch (error) {
            Planner.toast(error.message, true);
            if (finishReason) automaticStopFailed = true;
        } finally { pending = false; draw(); }
    }
    function draw() {
        const now = Date.now() + clockOffset;
        const unavailable = option => option?.dataset.unavailable || (option?.dataset.end && Date.parse(option.dataset.end) <= now);
        for (const option of [...schedule.options]) {
            if (option.value !== schedule.value && unavailable(option)) option.remove();
        }
        timerInputs.forEach(input => { input.disabled = initializing || pending || !!running; });
        if (running) availability.textContent = running.scheduleItemId != null ? "Phiên đang gắn với công việc này." : "Đang chạy phiên độc lập.";
        else if (unavailable(schedule.selectedOptions[0]))
            availability.textContent = "Công việc đã chọn không còn diễn ra. Hãy chọn công việc khác hoặc chọn phiên độc lập.";
        else availability.textContent = schedule.options.length > 1 ? "Chỉ có thể ghi nhận vào công việc đang diễn ra."
            : "Hiện không có công việc đang diễn ra. Bạn có thể bắt đầu phiên độc lập.";
        buttons.forEach(button => {
            const action = button.dataset.focusCommand;
            button.disabled = pending || (!running && !(breakAt && action === "reset")) ||
                (action === "pause" && !running?.resumedAt) || (action === "resume" && !!running?.resumedAt);
        });
        startButton.disabled = initializing || pending || !!running || breakAt !== null;
        let duration = modeSeconds();
        let remain = duration;
        if (running) {
            duration = running.targetSeconds;
            const until = running.scheduleEndsAt ? Date.parse(running.scheduleEndsAt) : Infinity;
            const elapsed = running.activeSeconds + (running.resumedAt ? Math.max(0, (Math.min(now, until) - Date.parse(running.resumedAt)) / 1000) : 0);
            remain = Math.max(0, duration - elapsed);
            phase.textContent = running.resumedAt ? "Đang tập trung" : "Tạm dừng";
            if (!pending && !automaticStopFailed && (remain <= 0 || now >= until))
                void change("stop", remain <= 0 ? "timer" : "schedule");
        } else if (breakAt) {
            duration = breakDuration;
            remain = Math.max(0, (breakAt - Date.now()) / 1000);
            phase.textContent = "Đang nghỉ";
            if (remain <= 0) { breakAt = null; rememberBreak(); alertUser("Đã hết giờ nghỉ."); }
        } else phase.textContent = "Sẵn sàng";
        display.textContent = format(Math.ceil(remain));
        ring.style.setProperty("--progress", Math.max(0, 100 * (1 - remain / Math.max(1, duration))) + "%");
    }
    buttons.forEach(button => button.addEventListener("click", async () => {
        if (button.dataset.focusCommand === "reset") {
            if (!await Planner.confirm("Đặt lại đồng hồ và bỏ thời gian chưa lưu?")) return;
            if (breakAt) { breakAt = null; rememberBreak(); draw(); return; }
        }
        await change(button.dataset.focusCommand);
    }));
    form.addEventListener("input", draw);
    form.addEventListener("submit", async event => {
        event.preventDefault();
        if (initializing || pending || running || breakAt) return;
        const input = new FormData(form);
        pending = true;
        draw();
        void prepareAudio().catch(() => {});
        try {
            capture(await Planner.fetch("/focus/start", { method: "POST", body: input, multipart: true }));
        } catch (error) {
            if (!Planner.showFieldErrors(form, error)) Planner.toast(error.message, true);
            else if (Object.keys(error.fields || {}).some(field => field.toLowerCase() === "scheduleitemid")) void refreshOptions();
        }
        finally { pending = false; draw(); }
    });
    document.querySelector("[data-focus-notify]")?.addEventListener("click", async () => {
        await prepareAudio();
        if (!("Notification" in window)) { Planner.toast("Trình duyệt chưa hỗ trợ thông báo.", true); return; }
        const result = await Notification.requestPermission();
        Planner.toast(result === "granted" ? "Đã bật thông báo." : "Trình duyệt chưa cấp quyền thông báo.", result !== "granted");
    });
    draw();
    Planner.fetch("/focus/current").then(capture).catch(error => Planner.toast(error.message, true))
        .finally(() => { initializing = false; draw(); });
    document.addEventListener("visibilitychange", refreshOptions);
    setInterval(refreshOptions, 20000);
    setInterval(draw, 250);
}
