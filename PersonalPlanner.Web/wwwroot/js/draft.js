"use strict";

const editor = document.querySelector("[data-draft-editor]");
if (editor) {
    const rows = editor.querySelector("[data-draft-rows]");
    const json = editor.querySelector("[data-draft-json]");
    let documentData;
    let changed = false;
    const timeOnly = editor.dataset.timeOnly === "true";
    const fields = [
        ["title", "Tiêu đề"], ["category", "Danh mục"], ["type", "Loại"],
        ["startAt", "Bắt đầu (ISO)"], ["endAt", "Kết thúc (ISO)"]
    ];
    function render() {
        rows.replaceChildren();
        if (!documentData?.scheduleItems) return;
        documentData.scheduleItems.forEach((task, index) => {
            const line = document.createElement("div");
            line.className = "draft-row";
            if (timeOnly) {
                const title = document.createElement("strong");
                title.textContent = task.title;
                line.append(title);
            }
            for (const [key, title] of fields) {
                if (timeOnly && key !== "startAt" && key !== "endAt") continue;
                const input = document.createElement(key === "type" ? "select" : "input");
                input.className = key === "type" ? "form-select" : "form-control";
                input.setAttribute("aria-label", title + " " + (index + 1));
                if (key === "type") {
                    for (const type of ["Study", "Work", "Rest", "Sleep", "Personal"]) input.add(new Option(type, type));
                }
                input.value = task[key] || "";
                input.addEventListener("input", () => { task[key] = input.value; changed = true; });
                line.append(input);
            }
            const remove = document.createElement("button");
            remove.type = "button";
            remove.className = "btn btn-sm btn-outline-danger";
            remove.textContent = "Xóa";
            remove.addEventListener("click", () => {
                documentData.scheduleItems.splice(index, 1);
                changed = true;
                render();
            });
            if (!timeOnly) line.append(remove);
            rows.append(line);
        });
    }
    function parse() {
        try {
            const value = JSON.parse(json.value);
            documentData = Array.isArray(value.scheduleItems) ? value : null;
        } catch { documentData = null; }
        changed = false;
        render();
    }
    function apply() {
        if (!changed || !documentData) return;
        for (const item of documentData.scheduleItems) {
            item.durationMinutes = (Date.parse(item.endAt) - Date.parse(item.startAt)) / 60000;
        }
        json.value = JSON.stringify(documentData, null, 2);
        changed = false;
    }
    parse();
    json.addEventListener("change", parse);
    editor.querySelector("[data-draft-apply]").addEventListener("click", apply);
    editor.addEventListener("submit", apply);
    editor.querySelector("[data-draft-add]")?.addEventListener("click", () => {
        if (!documentData) {
            Planner.showFieldErrors(editor, { fields: { json: ["Hãy sửa JSON trước khi thêm dòng."] } });
            return;
        }
        const last = documentData.scheduleItems.at(-1);
        const offset = (last?.startAt || "").match(/[+-]\d{2}:\d{2}$/)?.[0] || "+07:00";
        documentData.scheduleItems.push({
            title: "Công việc mới", category: "Sinh hoạt", type: "Personal",
            startAt: documentData.date + "T08:00:00" + offset, endAt: documentData.date + "T08:30:00" + offset,
            durationMinutes: 30, priority: "Medium", description: "", objectives: [], topics: [], checklist: [], resources: [], notes: ""
        });
        changed = true;
        render();
    });
}
