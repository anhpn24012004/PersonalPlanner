"use strict";

self.addEventListener("push", event => {
    let message = {};
    try { message = event.data?.json() ?? {}; } catch {}
    event.waitUntil(self.registration.showNotification("Personal Planner", {
        body: typeof message.body === "string" ? message.body : "Bạn có thông báo mới.",
        tag: typeof message.tag === "string" ? message.tag : "planner-notification"
    }));
});

self.addEventListener("notificationclick", event => {
    event.notification.close();
    event.waitUntil((async () => {
        const url = new URL("/notifications/center", self.location.origin).href;
        const windows = await self.clients.matchAll({ type: "window", includeUncontrolled: true });
        const current = windows.find(window => window.url === url);
        if (current) await current.focus();
        else await self.clients.openWindow(url);
    })());
});
