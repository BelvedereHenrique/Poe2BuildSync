// Offline conversion of pinned export files from obj/. Run from the repository root.
import { readFileSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';

function read(name, expected) {
    const bytes = readFileSync('obj/' + name + '.json');
    if (createHash('sha256').update(bytes).digest('hex') !== expected)
        throw Error('Review the export revision before updating ' + name);
    return Object.entries(JSON.parse(bytes));
}

const items = read('base_items', '6067105319edb820c092e4f99ce33c7fc1abd5d5599385e8143a3a49e7846d63');
const bases = items
    .filter(([id, b]) => b.item_class === 'Boots' && b.release_state === 'released' &&
        !id.endsWith('Demigod') && !b.tags.includes('runeforged') && !b.name.startsWith('Runemastered '))
    .map(([id, b]) => ({ Id: id.split('/').pop(), Name: b.name, Drop: b.drop_level, Tags: b.tags }));
const mods = read('mods', '99447183d6159b39ff4c994247d710e48f9a4f461a4fa86ff9754e954bc9bda6');
const affixes = [];
for (const [id, m] of mods) {
    if (m.domain !== 'item' || !['prefix','suffix','corrupted'].includes(m.generation_type)) continue;
    const eligible = bases.filter(b => m.spawn_weights.find(w => b.Tags.includes(w.tag))?.weight > 0);
    if (!eligible.length) continue;
    const tags = [...new Set(eligible.map(b => b.Tags[0]))];
    if (bases.some(b => tags.includes(b.Tags[0]) !== eligible.includes(b))) throw Error(id);
    affixes.push({Id:id, Family:m.type, Groups:m.groups, Side:m.generation_type,
        Level:m.required_level, Tags:tags, Stats:m.stats.map(s => s.id),
        Text:m.text.replace(/\[(?:[^|\]]+\|)?([^\]]+)\]/g,'$1').replaceAll('\n',' · ')});
}
for (const mod of affixes) {
    const family = affixes.filter(a => a.Family === mod.Family && a.Side === mod.Side);
    if (family.some(a => a.Tags.join() !== mod.Tags.join()) ||
        new Set(family.map(a => a.Level)).size !== family.length) throw Error(mod.Id);
    mod.Tier = family.filter(a => a.Level >= mod.Level).length;
}
console.log(bases.length, affixes.length);
const released = new Map(items.filter(([,b]) => b.release_state === 'released'));
const augments = read('augments','01399692697ca5beafe94e70cdbdb026e387010bf8c17a39a65b53cf9d533285');
const clean = text => text.replace(/\[(?:[^|\]]+\|)?([^\]]+)\]/g,'$1').replaceAll('\n',' · ');
const sockets = [];
for (const [id, a] of augments) {
    const effect = a.categories.Boots ?? a.categories.Armour ?? a.categories.All;
    if (released.has(id) && effect)
        sockets.push({Name:released.get(id).name, Text:clean(effect.stat_text?.join(' · ') || 'Effect unknown')});
}
const special = {
    EssenceLocalRuneAndSoulCoreEffect1: 'Essence of Horror',
    AlloySpiritOnBoots1: 'Mystic Alloy',
    AlloySkillEffectDuration1: 'Cyclonic Alloy',
    AlloyTemporaryMinionSkillLimit1: 'Expansive Alloy',
    AlloyLocalWardIncreasePercent1: 'Sovereign Alloy'
};
const sources = [];
for (const [id, m] of mods) {
    const currency = special[id];
    if (!currency && m.domain !== 'desecrated') continue;
    const eligible = currency ? bases : bases.filter(b => m.spawn_weights.find(w => b.Tags.includes(w.tag))?.weight > 0);
    if (!eligible.length) continue;
    sources.push({Id:id, Family:m.type, Groups:m.groups, Side:m.generation_type, Level:m.required_level,
        Tags:[...new Set(eligible.map(b => b.Tags[0]))], Stats:m.stats.map(s => s.id), Text:clean(m.text),
        Tier:1, Special:currency ?? 'Desecration'});
}
const materials = [...released.values()].filter(b => b.tags.includes('essence') || b.name.endsWith(' Alloy') ||
    b.item_class === 'Omen' || ['Gnawed Rib','Preserved Rib','Ancient Rib','Vaal Orb',"Architect's Orb",
    "Kopec's Orb of Sacrifice","Vaal Armourer's Infuser","Artificer's Orb","Armourer's Scrap",'Fracturing Orb',
    'Divine Orb','Orb of Chance','Mirror of Kalandra'].includes(b.name))
    .map(b => b.name).sort();
if (sources.filter(s => s.Special !== 'Desecration').length !== Object.keys(special).length ||
    materials.filter(n => n.includes('Essence of ')).length !== 82) throw Error('Review mechanics');
const names = new Set([...materials,...sockets.map(s => s.Name),'Orb of Alchemy','Orb of Annulment',
    ...['','Greater ','Perfect '].flatMap(p=>['Orb of Transmutation','Orb of Augmentation','Regal Orb','Exalted Orb','Chaos Orb'].map(n=>p+n))]);
const ids = Object.fromEntries([...released].filter(([,b]) => names.has(b.name)));
const marketIds = Object.fromEntries(Object.entries(ids).filter(([,b]) =>
    Object.values(ids).filter(i=>i.name === b.name).length === 1).map(([id,b])=>[id,b.name]));
const inventory = [...released].filter(([,b])=>['StackableCurrency','Omen','SoulCore'].includes(b.item_class))
    .map(([id,b])=>({Id:id,Class:b.item_class,Name:b.name || id.split('/').pop()}));
if (inventory.length !== 1253) throw Error('Reconcile the currency inventory before changing snapshots');
writeFileSync('Crafting/Mechanics.json', JSON.stringify({Version:'1.0.0.5.3', Inventory:inventory, Materials:materials, MarketIds:marketIds,
    Sources:sources, Sockets:sockets.sort((a,b) => a.Name.localeCompare(b.Name,'en'))},null,2) + '\n');
const lines = values => values.map(v => '  ' + JSON.stringify(v)).join(',\n');
writeFileSync('Crafting/Boots.json', '{"Version":"1.0.0.5.3","Bases":[\n' + lines(bases) +
    '\n],"Affixes":[\n' + lines(affixes) + '\n]}\n');
