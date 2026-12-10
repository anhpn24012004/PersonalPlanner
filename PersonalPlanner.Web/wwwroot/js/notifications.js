"use strict";

const pushPanel = document.querySelector("[data-push-key]");
const pushStatus = pushPanel?.querySelector("[data-push-status]");
if (pushStatus) {
    const controls = [...pushPanel.querySelectorAll("[data-push-action]")];
    if (!window.isSecureContext || !("serviceWorker" in navigator) || !("PushManager" in window) || !("Notification" in window)) {
        pushStatus.textContent = "Thiết bị này chưa hỗ trợ Web Push trên trang hiện tại.";
        controls.forEach(control => control.disabled = true);
    } else {
        const decodeKey = value => Uint8Array.from(
            atob(value.replace(/-/g, "+").replace(/_/g, "/").padEnd(Math.ceil(value.length / 4) * 4, "=")),
            character => character.charCodeAt(0));
        for (const control of controls) control.addEventListener("click", async () => {
            controls.forEach(button => button.disabled = true);
            try {
                const action = control.dataset.pushAction;
                if (action === "subscribe" && await Notification.requestPermission() !== "granted")
                    throw new Error("Trình duyệt chưa cấp quyền thông báo.");
                const worker = await navigator.serviceWorker.register("/planner-push.js");
                const active = worker.active ? worker : await navigator.serviceWorker.ready;
                let device = await active.pushManager.getSubscription();
                if (action === "subscribe") {
                    device ??= await active.pushManager.subscribe({ userVisibleOnly: true,
                        applicationServerKey: decodeKey(pushPanel.dataset.pushKey) });
                    const { endpoint, keys } = device.toJSON();
                    await Planner.fetch("/notifications/push/subscribe", { method: "POST",
                        body: { endpoint, publicKey: keys.p256dh, authSecret: keys.auth } });
                    pushStatus.textContent = "Đã đăng ký thông báo trên thiết bị này.";
                    return;
                }
                if (!device) throw new Error("Thiết bị này chưa đăng ký.");
                const result = await Planner.fetch("/notifications/push/" + action, { method: "POST", body: { endpoint: device.endpoint } });
                if (action === "unsubscribe") {
                    await device.unsubscribe();
                    pushStatus.textContent = "Đã tắt thông báo trên thiết bị này.";
                } else pushStatus.textContent = result.message;
            } catch (error) { pushStatus.textContent = error.message; }
            finally { controls.forEach(button => button.disabled = false); }
        });
    }
}
