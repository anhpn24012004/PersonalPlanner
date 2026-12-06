"use strict";

const palette = ["#7354eb", "#4385e0", "#24a68a", "#e6a34b", "#9870ce"];
const buildCharts = () => {
    if (!window.Chart) return;
    const body = getComputedStyle(document.body);
    const muted = body.getPropertyValue("--muted").trim();
    const border = body.getPropertyValue("--line").trim();
    const soft = body.getPropertyValue("--soft").trim();
    for (const host of document.querySelectorAll("[data-dashboard]")) {
        const data = JSON.parse(host.dataset.chartJson);
        const chartMode = host.querySelector("[data-chart-view]");
        const activity = host.querySelector("canvas[data-activity]");
        const drawActivity = () => {
            Chart.getChart(activity)?.destroy();
            new Chart(activity, {
                type: chartMode?.value || "bar",
                data: {
                    labels: data.weekly.map(x => x.label),
                    datasets: [
                        { label: "Dự kiến", data: data.weekly.map(x => x.planned), backgroundColor: "#7154ee", borderColor: "#7154ee", borderRadius: 5, tension: .3 },
                        { label: "Thực tế", data: data.weekly.map(x => x.actual), backgroundColor: "#c9b9ff", borderColor: "#a78afb", borderRadius: 5, tension: .3 }
                    ]
                },
                options: {
                    animation: false, responsive: true, maintainAspectRatio: false,
                    plugins: { legend: { display: false } },
                    scales: { x: { ticks: { color: muted }, grid: { display: false } },
                        y: { beginAtZero: true, suggestedMax: 60, ticks: { color: muted, callback: x => x + "p" }, grid: { color: border } } }
                }
            });
        };
        if (activity) {
            drawActivity();
            if (chartMode) chartMode.onchange = drawActivity;
        }
        const donut = host.querySelector("canvas[data-distribution]");
        const legend = host.querySelector("[data-distribution-legend]");
        const entries = data.distribution.filter(x => x.minutes > 0).sort((a, b) => b.minutes - a.minutes);
        if (donut) {
            Chart.getChart(donut)?.destroy();
            new Chart(donut, {
                type: "doughnut",
                data: { labels: entries.length ? entries.map(x => x.name) : ["Chưa có dữ liệu"],
                    datasets: [{ data: entries.length ? entries.map(x => x.minutes) : [1],
                        backgroundColor: entries.length ? entries.map(x => x.color) : [soft], borderWidth: 0, hoverOffset: 3 }] },
                options: { animation: false, responsive: true, cutout: "76%", maintainAspectRatio: false,
                    plugins: { legend: { display: false }, tooltip: { enabled: entries.length > 0 } } }
            });
            host.querySelector("[data-total]").textContent = entries.reduce((sum, x) => sum + x.minutes, 0);
            legend.replaceChildren();
            if (!entries.length) legend.textContent = "Chưa có thời lượng trong kỳ.";
            for (const entry of entries) {
                const line = document.createElement("div");
                line.className = "chart-item";
                const swatch = document.createElement("i");
                swatch.className = "swatch";
                swatch.style.backgroundColor = entry.color;
                const label = document.createElement("span");
                label.textContent = entry.name;
                const number = document.createElement("strong");
                number.textContent = entry.minutes + "p";
                line.append(swatch, label, number);
                legend.append(line);
            }
        }
        for (const kind of ["work", "rest", "sleep"]) {
            const elem = host.querySelector("[data-" + kind + "]");
            if (elem) elem.textContent = data[kind] + " phút";
        }
        const heat = host.querySelector("[data-heatmap]");
        if (heat) {
            heat.replaceChildren();
            for (const day of data.heat) {
                const cell = document.createElement("span");
                cell.title = day.label + " · " + day.minutes + " phút";
                cell.setAttribute("aria-label", cell.title);
                cell.style.setProperty("--fill", Math.min(95, day.minutes / 3) + "%");
                heat.append(cell);
            }
            host.querySelector("[data-streak]").textContent = data.streak;
        }
    }
    for (const host of document.querySelectorAll("[data-draft-chart]")) {
        const rows = JSON.parse(host.dataset.draftChart);
        const labels = { Study: "Học tập", Work: "Làm việc", Rest: "Nghỉ", Sleep: "Ngủ", Personal: "Sinh hoạt" };
        const canvas = host.querySelector("canvas");
        Chart.getChart(canvas)?.destroy();
        new Chart(canvas, { type: "doughnut",
            data: { labels: Object.keys(rows).map(key => labels[key]), datasets: [{ data: Object.values(rows), backgroundColor: palette, borderWidth: 0 }] },
            options: { animation: false, cutout: "69%", maintainAspectRatio: false, plugins: { legend: { display: false } } } });
    }
};
buildCharts();
document.addEventListener("planner:theme", buildCharts);
