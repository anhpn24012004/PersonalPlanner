"use strict";

const host = document.querySelector("[data-calendar]");
if (host && window.FullCalendar) {
    host.replaceChildren();
    const zone = host.dataset.zone;
    let events = [];
    const stamp = date => luxon.DateTime.fromJSDate(date, { zone }).toFormat("yyyy-MM-dd'T'HH:mm");
    const edit = start => location.assign("/schedule/edit?start=" + encodeURIComponent(start));
    const move = async info => {
        const start = info.event.start.toISOString();
        const end = (info.event.end || new Date(info.event.start.getTime() + 3600000)).toISOString();
        const routine = info.event.extendedProps.routine;
        if (routine) {
            if (!await Planner.confirm("Đổi giờ riêng cho lần xuất hiện này?")) { info.revert(); return; }
            try {
                await Planner.fetch("/calendar/routine-move", { method: "POST",
                    body: { id: routine, date: info.event.extendedProps.originalDay, start, end } });
                calendar.refetchEvents();
            } catch (error) { info.revert(); Planner.toast(error.message, true); }
            return;
        }
        const submit = accept => Planner.fetch("/calendar/move", { method: "POST", body: { id: info.event.id, start, end, accept } });
        try { await submit(false); }
        catch (error) {
            if (error.status !== 409 || !await Planner.confirm(error.message + " Vẫn lưu?")) {
                info.revert();
                Planner.toast(error.message, true);
                return;
            }
            try { await submit(true); }
            catch (second) { info.revert(); Planner.toast(second.message, true); return; }
        }
        Planner.toast("Đã cập nhật khung giờ.");
        calendar.refetchEvents();
    };
    function updateDayLabels() {
        const local = value => luxon.DateTime.fromISO(value, { zone });
        for (const cell of host.querySelectorAll(".fc-daygrid-day[data-date]")) {
            cell.querySelector(".day-total")?.remove();
            const first = local(cell.dataset.date);
            const end = first.plus({ days: 1 });
            const matching = events.filter(row => local(row.start) < end && local(row.end) > first);
            if (!matching.length) continue;
            const minutes = matching.filter(x => x.extendedProps.study).reduce((total, item) =>
                total + (Math.min(end.toMillis(), local(item.end).toMillis()) -
                    Math.max(first.toMillis(), local(item.start).toMillis())) / 60000, 0);
            const badge = document.createElement("small");
            badge.className = "day-total";
            badge.textContent = Math.round(minutes) + "p học · " + matching.filter(x => x.extendedProps.done).length + "/" + matching.length;
            cell.querySelector(".fc-daygrid-day-frame")?.append(badge);
        }
    }
    const calendar = new FullCalendar.Calendar(host, {
        locale: "vi", initialDate: host.dataset.date, initialView: host.dataset.mode,
        timeZone: zone, firstDay: 1, nowIndicator: true, editable: true, selectable: true,
        height: "auto", eventDisplay: "block", dayMaxEvents: 4, scrollTime: "07:00:00",
        buttonText: { today: "Hôm nay", month: "Tháng", week: "Tuần", day: "Ngày", list: "Agenda" },
        headerToolbar: { left: "prev,next today", center: "title", right: "timeGridDay,timeGridWeek,dayGridMonth,listWeek" },
        events: async (info, success, failure) => {
            try {
                events = await Planner.fetch("/calendar/events?" + new URLSearchParams({ start: info.startStr, end: info.endStr }));
                success(events);
                requestAnimationFrame(updateDayLabels);
            } catch (error) { failure(error); Planner.toast(error.message, true); }
        },
        dateClick: info => edit(info.allDay ? info.dateStr + "T08:00" : stamp(info.date)),
        select: info => {
            if (!info.allDay) location.assign("/schedule/edit?" + new URLSearchParams({ start: stamp(info.start), end: stamp(info.end) }));
        },
        eventClick: info => {
            if (info.event.extendedProps.routine) return;
            if (!info.event.url || info.jsEvent.ctrlKey || info.jsEvent.metaKey || info.jsEvent.shiftKey) return;
            info.jsEvent.preventDefault();
            void Planner.openTask(info.event.url);
        },
        eventDrop: move, eventResize: move
    });
    calendar.render();
}
