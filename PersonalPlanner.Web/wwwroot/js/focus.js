"use strict";

const focusPane = document.querySelector("[data-focus]");
if (focusPane) {
    const form = focusPane.querySelector("[data-focus-form]");
    const display = focusPane.querySelector("[data-focus-time]");
    const phase = focusPane.querySelector("[data-focus-status]");
    const ring = focusPane.querySelector("[data-focus-ring]");
    const startButton = focusPane.querySelector("[data-focus-start]");
    const history = focusPane.querySelector("[data-focus-history]");
    const buttons = [...focusPane.querySelectorAll("[data-focus-command]")];
    let running = null;
    let clockOffset = 0;
    let pending = false;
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
        if (value) {
            clockOffset = Date.parse(value.serverNow) - Date.now();
            breakAt = null;
            rememberBreak();
        }
    }
    async function change(action, completed = false) {
        if (!running || pending) return;
        pending = true;
        try {
            const value = await Planner.fetch("/focus/" + running.id + "/" + action, { method: "POST" });
            if (action === "stop" || action === "reset") {
                capture(null);
                if (action === "stop") {
                    focusPane.querySelector("[data-focus-empty]")?.remove();
                    const label = document.createElement("div");
                    label.className = "list-line";
                    label.textContent = value.mode + " · " + value.activeSeconds + " giây";
                    history.prepend(label);
                }
                if (completed) {
                    alertUser("Đã hết giờ tập trung.");
                    if (value.breakSeconds > 0) {
                        breakDuration = value.breakSeconds;
                        breakAt = Date.now() + value.breakSeconds * 1000;
                        rememberBreak();
                    }
                }
            } else capture(value);
        } catch (error) {
            Planner.toast(error.message, true);
            if (completed) capture(null);
        } finally { pending = false; draw(); }
    }
    function draw() {
        document.querySelectorAll("[data-focus-command]").forEach(button => {
            const action = button.dataset.focusCommand;
            button.disabled = pending || (!running && !(breakAt && action === "reset")) ||
                (action === "pause" && !running?.resumedAt) || (action === "resume" && !!running?.resumedAt);
        });
        startButton.disabled = pending || !!running || breakAt !== null;
        let duration = modeSeconds();
        let remain = duration;
        if (running) {
            duration = running.targetSeconds;
            const elapsed = running.activeSeconds + (running.resumedAt ? Math.max(0, (Date.now() + clockOffset - Date.parse(running.resumedAt)) / 1000) : 0);
            remain = Math.max(0, duration - elapsed);
            phase.textContent = running.resumedAt ? "Đang tập trung" : "Tạm dừng";
            if (remain <= 0 && !pending) void change("stop", true);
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
        if (pending || running) return;
        pending = true;
        try {
            await prepareAudio();
            capture(await Planner.fetch("/focus/start", { method: "POST", body: new FormData(form), multipart: true }));
        } catch (error) { Planner.toast(error.message, true); }
        finally { pending = false; draw(); }
    });
    document.querySelector("[data-focus-notify]")?.addEventListener("click", async () => {
        await prepareAudio();
        if (!("Notification" in window)) { Planner.toast("Trình duyệt chưa hỗ trợ thông báo.", true); return; }
        const result = await Notification.requestPermission();
        Planner.toast(result === "granted" ? "Đã bật thông báo." : "Trình duyệt chưa cấp quyền thông báo.", result !== "granted");
    });
    Planner.fetch("/focus/current").then(capture).then(draw).catch(error => Planner.toast(error.message, true));
    setInterval(draw, 250);
}
