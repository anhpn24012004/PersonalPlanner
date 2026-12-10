"use strict";

(() => {
    const root = document.querySelector("#planning-assistant");
    if (!root) return;

    const urls = root.dataset;
    const ui = Object.fromEntries(["stage", "counter", "progress", "title", "hint", "error", "body", "actions",
        "busy", "busy-label", "aside"].map(key => [key, root.querySelector("[data-plan-" + key + "]")]));
    const baseAside = ui.aside.firstElementChild;
    const dateFormat = new Intl.DateTimeFormat("vi-VN", { dateStyle: "full", timeZone: "UTC" });
    let state;
    let pending = false;
    let pollTimer;
    let fieldId = 0;

    function element(tag, classes, text) {
        const node = document.createElement(tag);
        if (classes) node.className = classes;
        if (text) node.textContent = text;
        return node;
    }

    function button(text, callback, style = "outline-secondary") {
        const node = element("button", "btn btn-" + style, text);
        node.type = "button";
        node.addEventListener("click", callback);
        return node;
    }

    function link(text, href, style = "primary") {
        const node = element("a", "btn btn-" + style, text);
        node.href = href;
        return node;
    }

    function dateLabel(iso) {
        return dateFormat.format(new Date(iso + "T00:00:00Z"));
    }

    function showError(message) {
        ui.error.textContent = message || "";
        ui.error.hidden = !message;
    }

    function loading(value, label = "Đang lưu câu trả lời…") {
        pending = value;
        root.querySelectorAll("button").forEach(node => {
            if (value && !node.disabled) {
                node.dataset.pending = "true";
                node.disabled = true;
            } else if (!value && node.dataset.pending) {
                node.disabled = false;
                delete node.dataset.pending;
            }
        });
        ui["busy-label"].textContent = label;
        ui.busy.hidden = !value;
        ui.body.setAttribute("aria-busy", String(value));
    }

    async function refresh(focus = false) {
        if (pending) return;
        clearTimeout(pollTimer);
        loading(true, "Đang tải phiên…");
        showError("");
        try {
            state = await Planner.fetch(urls.stateUrl);
            render(focus);
        } catch (error) {
            showError(error.message);
            if (state?.status === "Generating") schedulePoll();
            else ui.actions.replaceChildren(button("Thử tải lại", () => refresh(true)));
        } finally {
            loading(false);
        }
    }

    function schedulePoll() {
        clearTimeout(pollTimer);
        pollTimer = setTimeout(() => refresh(), 2500);
    }

    async function change(action, step, values) {
        if (pending) return;
        const generating = action === "generate";
        const requestUrl = generating ? urls.generateUrl + "?revision=" + state.revision : urls.changeUrl;
        loading(true, generating ? "Đang tạo và kiểm tra bản nháp…" : "Đang lưu câu trả lời…");
        showError("");
        try {
            state = await Planner.fetch(requestUrl, {
                method: "POST",
                jsonBody: !generating,
                body: generating ? undefined : { action, revision: state.revision, step, values }
            });
            render(true);
        } catch (error) {
            if (generating || error.status === 409) {
                try {
                    const latest = await Planner.fetch(urls.stateUrl);
                    if (latest.revision !== state.revision || latest.status !== state.status) {
                        state = latest;
                        render(true);
                    }
                } catch {
                    ui.actions.append(button("Tải lại phiên", () => refresh(true)));
                }
            }
            const form = ui.body.querySelector("form");
            if (!form || !Planner.showFieldErrors(form, error)) showError(error.message);
        } finally {
            loading(false);
        }
    }

    function fieldControl(field, initial) {
        if (field.type === "multi") return multiControl(field, initial);

        const wrapper = element("div", field.type === "textarea" || field.type === "checkbox" ? "planning-wide" : "");
        const input = element(field.type === "textarea" ? "textarea" : field.type === "select" ? "select" : "input");
        input.id = "planning-field-" + ++fieldId;
        input.name = field.key;
        const label = element("label", "", field.label);
        label.htmlFor = input.id;
        input.required = field.required;
        if (field.type === "checkbox") {
            input.type = "checkbox";
            input.checked = initial === true;
            label.className = "check-label";
            label.prepend(input);
            wrapper.append(label);
            return { wrapper, input, read: () => input.checked };
        }

        wrapper.append(label);
        input.className = field.type === "select" ? "form-select" : "form-control";
        if (field.type === "select") {
            input.add(new Option("AI tự quyết định", ""));
            field.options.forEach(option => input.add(new Option(option.label, option.value)));
        } else if (field.type === "textarea") {
            input.rows = 2;
        } else {
            input.type = field.type;
        }
        if (field.type === "date") {
            input.min = "2000-01-01";
            input.max = "2100-12-31";
        }
        if (field.type === "number" || field.type === "range") {
            input.min = field.min;
            input.max = field.max;
        }
        if (field.type === "text" || field.type === "textarea") input.maxLength = field.max;
        if (initial != null) input.value = initial;
        if (field.type === "range") {
            const output = element("output", "planning-range-value");
            output.htmlFor = input.id;
            const reset = button("Tự quyết định", () => {
                specified = false;
                update();
            }, "sm btn-outline-secondary");
            let specified = initial != null;
            const update = () => {
                output.textContent = specified ? input.value : "AI tự quyết định";
                reset.disabled = !specified;
            };
            input.className = "form-range";
            input.addEventListener("input", () => {
                specified = true;
                update();
            });
            update();
            const tools = element("div", "planning-range-tools");
            tools.append(output, reset);
            wrapper.append(input, tools);
            return { wrapper, input, read: () => specified ? Number(input.value) : undefined };
        }
        wrapper.append(input);
        return { wrapper, input, read: () => input.value === "" ? undefined :
            field.type === "number" ? Number(input.value) : input.value };
    }

    function multiControl(field, initial = []) {
        const wrapper = element("fieldset", "planning-wide");
        wrapper.append(element("legend", "visually-hidden", field.label));
        const options = element("div", "planning-options");
        const checks = field.options.map(option => {
            const label = element("label", "planning-option");
            const input = element("input");
            input.type = "checkbox";
            input.value = option.value;
            input.checked = initial.includes(option.value);
            input.addEventListener("change", () => {
                if (!input.checked) return;
                checks.filter(other => other !== input && (input.value === "auto" || other.value === "auto"))
                    .forEach(other => { other.checked = false; });
            });
            label.append(input, element("span", "", option.label));
            options.append(label);
            return input;
        });
        wrapper.append(options);
        checks.forEach(input => { input.name = field.key; });
        return { wrapper, input: checks.at(-1), read: () => checks.filter(input => input.checked).map(input => input.value) };
    }

    function fieldsGrid(container, fields, values) {
        const grid = element("div", "planning-fields");
        const controls = Object.fromEntries(fields.map(field => {
            const control = fieldControl(field, values?.[field.key]);
            grid.append(control.wrapper);
            return [field.key, control];
        }));
        container.append(grid);
        return controls;
    }

    function readFields(controls) {
        return Object.fromEntries(Object.entries(controls).map(([key, control]) => [key, control.read()]));
    }

    function rowEditor(form, question, values) {
        const rows = [];
        const list = element("div", "planning-row-list");
        const max = Number(urls.maxRows);
        const addButton = button(question.addLabel, () => add({}, true));

        function add(value, focus = false) {
            if (rows.length >= max) return;
            const row = element("div", "planning-row");
            const header = element("div", "planning-row-head");
            const name = element("strong", "", question.key === "fixed" ? "Lịch hẹn" : question.group);
            const remove = button("Xóa", () => {
                const index = rows.findIndex(item => item.node === row);
                rows.splice(index, 1);
                row.remove();
                addButton.disabled = false;
                addButton.focus();
            }, "sm btn-outline-danger");
            header.append(name, remove);
            row.append(header);
            const primary = question.key === "study" ? question.rowFields.slice(0, 2) : question.rowFields;
            const controls = fieldsGrid(row, primary, value);
            if (primary.length < question.rowFields.length) {
                const details = element("details", "planning-row-details");
                details.append(element("summary", "", "Chi tiết môn học"));
                Object.assign(controls, fieldsGrid(details, question.rowFields.slice(primary.length), value));
                row.append(details);
            }
            list.append(row);
            rows.push({ node: row, controls });
            addButton.disabled = rows.length === max;
            if (focus) Object.values(controls)[0].input.focus();
        }

        form.append(list, addButton);
        (values || []).forEach(value => add(value));
        return { add, read: () => rows.map((row, index) => {
            for (const [key, control] of Object.entries(row.controls)) {
                if (control.input) control.input.name = question.rowsKey + "[" + index + "]." + key;
            }
            return readFields(row.controls);
        }) };
    }

    function renderQuestion(question) {
        const values = state.values || {};
        const form = element("form", "planning-form");
        form.id = "planning-answer";
        const fields = fieldsGrid(form, question.fields, values);
        const rows = question.rowsKey ? rowEditor(form, question, values[question.rowsKey]) : null;

        if (question.key === "date") {
            const date = fields.day.input;
            const quick = element("div", "planning-actions");
            const tomorrow = new Date(state.today + "T00:00:00Z");
            tomorrow.setUTCDate(tomorrow.getUTCDate() + 1);
            const presets = [["Hôm nay", state.today], ["Ngày mai", tomorrow.toISOString().slice(0, 10)]];
            const suggestedDate = state.revision === 0 ? urls.preferredDate : null;
            date.value ||= suggestedDate || state.day;
            presets.forEach(([label, day]) => quick.append(button(label, () => {
                date.value = day;
                date.focus();
            }, "soft")));
            form.prepend(quick);
        }
        if (question.key === "fixed" && state.busy.length > 0) {
            const slots = element("ul", "planning-slots");
            state.busy.forEach(block => slots.append(element("li", "", block.start.slice(0, 5) + " – " + block.end.slice(0, 5))));
            form.append(slots);
        }
        form.addEventListener("submit", event => {
            event.preventDefault();
            const response = readFields(fields);
            if (question.key === "activities" && response.selected.length === 0) {
                Planner.showFieldErrors(form, { fields: { selected: ["Chọn ít nhất một hoạt động hoặc để AI tự cân đối."] } });
                form.querySelector("input").focus();
                return;
            }
            if (rows) response[question.rowsKey] = rows.read();
            change("answer", question.key, response);
        });
        ui.body.append(form);
        const next = element("button", "btn btn-primary", "Tiếp tục");
        next.type = "submit";
        next.setAttribute("form", form.id);
        ui.actions.append(next);
        if (!question.required) ui.actions.append(button("Bỏ qua · AI tự quyết định", () => change("skip", question.key)));
        if (state.previousStep) ui.actions.append(button("Quay lại", () => change("go", state.previousStep)));
        if (state.canReview) ui.actions.append(button("Xem tổng hợp", () => change("review"), "soft"));
        if (question.key === "study" && rows) {
            const quick = element("div", "planning-actions");
            state.suggestions.filter(item => item.kind === "subject").forEach(item => {
                quick.append(button("Thêm " + item.value, () => rows.add({
                    name: item.value, minutes: item.minutes, level: item.level, topic: item.topic, objective: item.objective
                }, true), "sm btn-soft"));
            });
            if (quick.childElementCount) form.prepend(quick);
        }
        const suggestionKind = question.key === "goals" ? "goal" : question.key === "focus" ? "energy" : null;
        const suggestion = state.suggestions.find(item => item.kind === suggestionKind);
        if (question.key === "focus" && suggestion && !state.answers.some(answer => answer.step === "focus"))
            ui.hint.textContent = "Mức năng lượng gợi ý lấy từ nhật ký gần nhất. Bạn có thể chỉnh hoặc bỏ qua.";
        if (suggestion) {
            const target = question.key === "goals" ? fields.main.input : fields.energy.input;
            const label = question.key === "goals" ? "Dùng mục tiêu " + suggestion.label : "Dùng mức năng lượng gần nhất";
            form.prepend(button(label, () => {
                target.value = suggestion.value;
                target.dispatchEvent(new Event("input"));
                target.focus();
            }, "sm btn-soft"));
        }
    }

    function answerList(editable, compact = false) {
        const list = element("ul", "planning-answers");
        const answers = compact ? state.answers.slice(-4).reverse() : state.answers;
        for (const answer of answers) {
            const li = element("li");
            const content = element("div");
            content.append(element("strong", "", answer.label));
            const lines = compact ? answer.lines.slice(0, 2) : answer.lines;
            lines.forEach(line => content.append(element("div", "planning-answer-line", line)));
            li.append(content);
            if (editable) {
                const edit = button("Sửa", () => change("go", answer.step), "sm btn-outline-secondary");
                edit.setAttribute("aria-label", "Sửa " + answer.label);
                li.append(edit);
            }
            list.append(li);
        }
        return list;
    }

    function renderReview() {
        if (state.issues.length) {
            const issues = element("div", "callout warning");
            issues.append(element("strong", "", "Cần điều chỉnh trước khi tạo lịch"));
            state.issues.forEach(issue => {
                const row = element("div", "planning-issue");
                row.append(element("span", "", issue.message),
                    button("Điều chỉnh", () => change("go", issue.step), "sm btn-outline-secondary"));
                issues.append(row);
            });
            ui.body.append(issues);
        }
        ui.body.append(answerList(true));
        const generate = button("Tạo lịch trình", () => change("generate"), "primary");
        generate.disabled = state.issues.length > 0;
        ui.actions.append(generate);
    }

    function renderAside() {
        ui.aside.replaceChildren(baseAside);
        const editable = state.question || state.status === "ReadyToGenerate";
        const actions = element("div", "planning-aside-actions");
        if (state.previousStep || state.status === "ReadyToGenerate") {
            actions.append(button("Dùng lại kế hoạch ngày trước", async () => {
                if (state.answers.length <= 1 || await Planner.confirm("Thay các câu trả lời hiện tại bằng kế hoạch của ngày trước?"))
                    change("reuse");
            }, "sm btn-outline-secondary"));
        }
        if (state.status !== "Generating" && state.status !== "NotStarted") {
            actions.append(button("Bắt đầu lại", async () => {
                if (!editable || await Planner.confirm("Bắt đầu lại và xóa các câu trả lời của phiên này?")) change("restart");
            }, "sm btn-outline-secondary"));
        }
        if (editable && state.revision > 0) {
            actions.append(button("Hủy phiên", async () => {
                if (await Planner.confirm("Hủy phiên lập lịch này?")) change("cancel");
            }, "sm btn-outline-danger"));
        }
        const oldActions = baseAside.querySelector(".planning-aside-actions");
        oldActions?.remove();
        if (actions.childElementCount) baseAside.append(actions);

        if (state.question && state.answers.length) {
            const panel = element("section", "card panel");
            panel.append(element("h2", "", "Câu trả lời gần đây"), answerList(true, true));
            ui.aside.append(panel);
        }
        if (state.suggestions.length) {
            const panel = element("section", "card panel");
            const list = element("ul", "planning-suggestions");
            panel.append(element("h2", "", "Gợi ý từ dữ liệu của bạn"), list);
            state.suggestions.forEach(item => {
                const li = element("li");
                li.append(element("strong", "", item.label), element("p", "", item.detail));
                list.append(li);
            });
            ui.aside.append(panel);
        }
    }

    function render(focus) {
        ui.body.replaceChildren();
        ui.actions.replaceChildren();
        ui.progress.max = state.total;
        ui.progress.value = state.question ? Math.max(0, state.position - 1) : state.total;
        ui.counter.textContent = state.question ? state.position + " / " + state.total : dateLabel(state.day);
        ui.hint.hidden = false;
        if (state.question) {
            ui.stage.textContent = state.question.group;
            ui.title.textContent = state.question.text;
            ui.hint.textContent = state.question.required ? "Chọn một câu trả lời để tiếp tục." : "Bạn có thể để trợ lý tự sắp xếp.";
            renderQuestion(state.question);
        } else {
            const labels = {
                ReadyToGenerate: ["Tổng hợp yêu cầu", "Mình sẽ lên lịch theo các lựa chọn này.", "Kiểm tra và chỉnh lại trước khi tạo bản nháp."],
                Generating: ["Đang tạo lịch", "Mình đang tạo bản nháp cho bạn.", "Bạn có thể quay lại trang này để kiểm tra kết quả."],
                Preview: ["Bản nháp", "Bản nháp đã sẵn sàng.", "Mở timeline để kiểm tra, chỉnh sửa và xác nhận lưu lịch."],
                Completed: ["Đã hoàn thành", "Lịch đã được xác nhận.", "Bạn có thể xem lại lịch trong không gian cá nhân."],
                Cancelled: ["Đã hủy", "Phiên lập lịch đã được hủy.", "Bắt đầu một phiên mới khi bạn muốn lập lịch."]
            };
            [ui.stage.textContent, ui.title.textContent, ui.hint.textContent] = labels[state.status];
            if (state.status === "ReadyToGenerate") renderReview();
            if (state.status === "Generating") {
                const status = element("div", "planning-status");
                status.append(element("span", "spinner-border spinner-border-sm"), element("span", "", "Đang chờ kết quả…"));
                ui.body.append(status);
                schedulePoll();
            }
            if (state.status === "Preview" && state.draftId)
                ui.actions.append(link("Xem timeline bản nháp", urls.draftRoot + "/draft/" + encodeURIComponent(state.draftId)));
            if (state.status === "Completed" && state.savedDay)
                ui.actions.append(link("Mở lịch đã lưu", urls.scheduleUrl + "?date=" + encodeURIComponent(state.savedDay)));
        }
        renderAside();
        if (focus) ui.title.focus({ preventScroll: true });
    }

    refresh();
})();
