"use strict";

const byId = id => document.getElementById(id);
const labels = {
    Helm1: "Helmet", BodyArmour1: "Body armour", Gloves1: "Gloves", Boots1: "Boots",
    Belt1: "Belt", Ring1: "Left ring", Ring2: "Right ring", Amulet1: "Amulet",
    Weapon: "Main hand", Offhand: "Off hand"
};
const symbols = {g: "✓", y: "↓", r: "×", n: "○"};
let builds = [], buildId, variantId, version;
let mode = location.hash === "#all" ? "All attributes" : "Inspector";
let weaponSet = 1, selected = "Ring2";

function element(tag, className = "", text = "") {
    const node = document.createElement(tag);
    node.className = className;
    node.textContent = text;
    return node;
}

function buttons(id, options, current, onSelect) {
    byId(id).replaceChildren(...options.map(([value, name]) => {
        const button = element("button", value === current ? "active" : "", name);
        button.setAttribute("aria-pressed", value === current);
        button.onclick = () => { onSelect(value); render(); };
        return button;
    }));
}

function image(url) {
    const img = element("img");
    img.alt = "";
    img.onerror = () => img.remove();
    img.src = url;
    return img;
}

function comparison(slot, gear) {
    const card = element("article");
    const heading = element("div", "line");
    const attributes = gear.rows.filter(row => row.state !== "info");
    const met = attributes.filter(row => row.state === "g").length;
    heading.append(element("b", "", labels[slot]), element("small", "push",
        gear.equipped ? met + " / " + attributes.length + " met" : "No saved item"));
    const pair = element("div", "pair");
    function item(label, name, url) {
        if (url) pair.append(image(url));
        const title = element("div");
        title.append(element("small", "", label), element("strong", "", name));
        pair.append(title);
    }
    item("Mobalytics", gear.name, gear.icon);
    item("Your item", gear.equipped ?? "Uninspected", gear.equippedIcon);
    card.append(heading, element("br"), pair);
    function row(state, attribute, yours, guide, description) {
        const line = element("div", "row " + state);
        line.append(element("strong", "", symbols[state]), element("span", "", attribute),
            element("span", "", yours), element("span", "", guide));
        line.title = description;
        card.append(line);
    }
    row("head", "Attribute", "Yours", "Guide", "");
    for (const r of attributes) row(r.state, r.attribute, r.actual, r.target, r.detail);
    for (const r of gear.rows.filter(row => row.state === "info")) {
        row("muted", r.attribute, r.actual, r.target, r.detail);
    }
    card.append(element("div", "info", gear.savedAt
        ? "Saved " + new Date(gear.savedAt).toLocaleString()
        : "Save an inspection to " + labels[slot].toLowerCase()));
    return card;
}

function inspector(slots) {
    const panel = element("section");
    const board = element("div", "board");
    const detail = element("div", "details");
    const controls = new Map();
    function select(slot) {
        selected = slot;
        for (const [key, button] of controls) {
            button.classList.toggle("sel", key === selected);
            button.setAttribute("aria-pressed", key === selected);
        }
        detail.replaceChildren(comparison(slot, slots[slot]));
    }
    for (const [key, name] of Object.entries(labels)) {
        const gear = slots[key];
        const control = element("button", "slot " + key);
        control.title = name + " · " + (gear?.name ?? "No guide item");
        control.setAttribute("aria-label", control.title);
        const fallback = () => control.prepend(element("small", "", name));
        if (gear?.icon) {
            const img = image(gear.icon);
            img.addEventListener("error", fallback);
            control.append(img);
        } else fallback();
        if (gear) {
            if (gear.isUnique) control.classList.add("unique");
            const dots = element("div", "dots");
            for (const r of gear.rows) {
                if (r.state !== "info") dots.append(element("i", r.state));
            }
            control.append(dots);
            control.onclick = () => select(key);
            controls.set(key, control);
        } else {
            control.classList.add("blank");
            control.disabled = true;
        }
        board.append(control);
    }
    select(slots[selected] ? selected : Object.keys(slots)[0]);
    panel.append(board, detail);
    return panel;
}

function render() {
    buttons("modes", ["Inspector", "All attributes"].map(name => [name, name]), mode, value => {
        mode = value;
        history.replaceState(null, "", value === "Inspector" ? "#inspector" : "#all");
    });
    const build = builds.find(b => b.id === buildId) ?? builds[0];
    const variant = build?.variants.find(v => v.id === variantId) ?? build?.variants[0];
    buildId = build?.id;
    variantId = variant?.id;
    const picker = byId("build");
    picker.replaceChildren(...builds.map(b => new Option(b.name, b.id)));
    picker.value = buildId;
    picker.disabled = !build;
    picker.onchange = () => { buildId = picker.value; variantId = null; weaponSet = 1; render(); };
    buttons("variants", build?.variants.map(v => [v.id, v.name]) ?? [], variantId, id => variantId = id);
    buttons("sets", [[1, "Set 1"], [2, "Set 2"]], weaponSet, set => weaponSet = set);
    const entries = (variant?.slots ?? []).filter(s => !s.weaponSet || s.weaponSet === weaponSet)
        .map(s => [s.weaponSet ? s.slot.slice(0, -1) : s.slot, s]);
    byId("count").textContent = entries.filter(([, s]) => s.equipped).length + " of " + entries.length + " slots saved";
    const content = byId("content");
    byId("hint").textContent = "";
    if (!entries.length) {
        content.textContent = build ? "No Mobalytics equipment available. Resync the guide or select another variant."
            : "Add or resync a guide in PoE2 Build Sync.";
    } else if (mode === "Inspector") {
        content.replaceChildren(inspector(Object.fromEntries(entries)));
        byId("hint").textContent = "Select a slot to compare. Each dot represents one guide attribute.";
    } else {
        const cards = element("div", "cards");
        for (const [key, gear] of entries) cards.append(comparison(key, gear));
        content.replaceChildren(cards);
    }
}

async function refresh() {
    try {
        const response = await fetch("gear", {headers: version ? {"If-None-Match": version} : {}});
        if (response.status !== 304) {
            if (!response.ok) throw new Error();
            const data = await response.json();
            if (!version) {
                buildId = data.active.build;
                variantId = data.active.variant;
            }
            builds = data.builds;
            render();
            version = response.headers.get("ETag");
        }
        byId("connection").textContent = "";
    } catch {
        byId("connection").textContent = "Disconnected · Reopen from Analyze if the app restarted";
    } finally {
        setTimeout(refresh, 2000);
    }
}
refresh();
