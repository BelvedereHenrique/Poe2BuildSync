// Run from the repository root with the pinned inputs in obj/. See docs/inspect.md.
import {readFileSync, writeFileSync} from "node:fs";
import {createHash} from "node:crypto";
import assert from "node:assert/strict";

function read(file, hash) {
    const bytes=readFileSync("obj/"+file);
    assert.equal(createHash("sha256").update(bytes).digest("hex"),hash,file);
    return bytes.toString("utf8").replace(/^\uFEFF/,"");
}

const items=read("inspect-items.ndjson","9dd37d4d8358d5e24f1ef544e58cd15d591470b825f700ba2eb89fdee3ea54c4")
    .trim().split(/\r?\n/).map(line=>JSON.parse(line));
const drops=JSON.parse(read("inspect-drop-tiers.json","19602e787a83370a3d64e162d72dbab7202a5374989fd030f424325909c10207"));
const bases=JSON.parse(read("base_items.json","6067105319edb820c092e4f99ce33c7fc1abd5d5599385e8143a3a49e7846d63"));
const augments=JSON.parse(read("augments.json","01399692697ca5beafe94e70cdbdb026e387010bf8c17a39a65b53cf9d533285"));

// The drop file is name-only. Bind only names with one ordinary identity in the English index.
const identities=items.filter(x=>x.namespace==="UNIQUE" && x.unique?.base &&
    !/Runeforged|Runemastered|Legacy/.test(x.unique.base));
const uniques=[];
for(const [Name,Source] of Object.entries(drops)) {
    const matches=identities.filter(x=>x.name===Name);
    if(matches.length!==1) continue;
    uniques.push({Name,Base:matches[0].unique.base,Source});
}
assert.equal(uniques.length,482);

const classes={"Warstaff":"Quarterstaves","Body Armour":"Body Armours","Boots":"Boots","Gloves":"Gloves",
    "TowerShield":"Tower Shields","CrestShield":"Crest Shields","Focus":"Foci","TrapTool":"Traps"};
const allowed=new Set(items.filter(x=>x.namespace==="ITEM" && x.craftable).map(x=>x.name));
const rows=new Map();
for(const [id,x] of Object.entries(bases)) {
    if(x.release_state!=="released" || !allowed.has(x.name) || !x.requirements?.level ||
        /Unique|Cruel|Ascendancy|Demigod|Verisium/.test(id) || x.tags.includes("runeforged") ||
        x.name.startsWith("Runemastered ") || x.tags.includes("str_dex_int_armour")) continue;
    const p=x.properties;
    const row={Class:classes[x.item_class] ?? x.item_class+"s", Name:x.name, Level:x.requirements.level};
    for (const [field,key] of [["armour","Armour"],["evasion","Evasion"],["energy_shield","Shield"]]) {
        if(!p[field]) continue;
        assert.equal(p[field].max,p[field].min);
        row[key]=p[field].min;
    }
    if(p.attack_time && p.physical_damage_min>0) {
        row.Min=p.physical_damage_min;
        row.Max=p.physical_damage_max;
        row.Time=p.attack_time;
        row.Crit=p.critical_strike_chance;
    } else if(!row.Armour && !row.Evasion && !row.Shield) continue;
    const key=row.Class+"|"+row.Name;
    // Merge interchangeable cosmetic variants only. Two distinct bases sharing a name stay unresolved.
    if(rows.has(key) && JSON.stringify(rows.get(key))!==JSON.stringify(row)) rows.set(key,null);
    else rows.set(key,row);
}
const equipment=[...rows.values()].filter(Boolean);
const iron=[];
for(const suffix of ["Lesser","","Greater","Perfect"]) {
    const id="Metadata/Items/SoulCores/RuneEnhance"+suffix;
    const categories=augments[id].categories;
    function amount(category,stat) {
        const c=categories[category];
        assert.deepEqual(c.stats,[{id:stat,local:true}]);
        const value=Number(c.stat_text[0].match(/^(\d+)% increased /)[1]);
        assert(value>0);
        return value;
    }
    iron.push({Name:bases[id].name,Armour:amount("Armour","local_armour_and_evasion_and_energy_shield_+%"),
        Weapon:amount("Martial Weapon","local_physical_damage_+%")});
}
const array=values=>"[\n"+values.map(x=>"  "+JSON.stringify(x)).join(",\n")+"\n]";
writeFileSync("Crafting/InspectData.json",'{"Revision":"1.0.0.5.3","DropRevision":"Exile UI 1.67.3 · 2026-12-26","Uniques":'+
    array(uniques)+',"Equipment":'+array(equipment)+',"Iron":'+array(iron)+'}\n');
console.log(uniques.length,"drop identities,",equipment.length,"equipment bases,",iron.length,"Iron Rune grades");
