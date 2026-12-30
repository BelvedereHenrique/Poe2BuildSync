// From repo root, pass the PoE2 stash template from Exile UI 7070974 as argv[2].
// See THIRD-PARTY-NOTICES.md for source and license. Use the same RePoE export as Crafting.
import { readFileSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
function read(path,sha) {
    const data=readFileSync(path);
    if(createHash('sha256').update(data).digest('hex')!==sha) throw Error('Review revision of '+path);
    return JSON.parse(data);
}
const tabs=read(process.argv[2],'a339caeef69a71a4e0366a3df51ee788b6f5add877f787c066188996b27f65bf');
const items=read('obj/base_items.json','6067105319edb820c092e4f99ce33c7fc1abd5d5599385e8143a3a49e7846d63');
const classes=['StackableCurrency','Support Skill Gem','UncutSkillGemStackable','SoulCore','Omen',
    'UncutSupportGemStackable','PinnacleKeyStackable','UncutReservationGemStackable','Breachstone',
    'Expedition2Logbooks','MapFragment','VaultKey','AtlasCurrency','IncubatorStackable'];
const Market=Object.fromEntries(Object.entries(items).filter(([,v])=>classes.includes(v.item_class) &&
    v.release_state==='released' && v.name && !v.name.startsWith('[DNT]')).map(([id,v])=>[id,v.name]));
Market['Metadata/Items/Currency/CurrencyConquerorsSanguarEssence']='Essence of the Sanguar';
Market['Metadata/Items/Currency/CurrencyConquerorsBloodboundEssence']='Bloodbound Essence';
Market['Metadata/Items/SoulCores/IdolBat']='Bat Idol';
const norm=s=>s.toLowerCase().replaceAll("'","").replace('an audience the king','an audience with the king');
const names=new Map(Object.values(Market).map(n=>[norm(n),n]));
const Tabs={};
for(const [id,title,gap] of [
    ['currency1','Currency',9],['delirium','Delirium',21],['essences','Essences',12],['ritual','Ritual',9],
    ['runes1','Runes I',8],['runes2','Runes II',18],['soulcores','Soul Cores',18],['idols','Idols',18],
    ['fragments','Fragments',18],['abyss','Abyss',16],['expedition','Expedition',18],['breach','Breach',18]]) {
    let x,y;
    const slots=Tabs[title]=[];
    // A zero axis continues the row at this tab's pitch or inherits the previous Y.
    for(const [left,top,label,variant] of tabs[id]) {
        const size=id==='essences'?60:72;
        x=left||x+gap+size; y=top||y;
        if(!variant) continue;
        if(!(x>0 && y>0 && x+size<=890 && y+size<=1440)) throw Error(label+' '+x+','+y);
        // The reference repeats Vitality on top of Blades before its own row.
        if(id==='runes2' && variant==='rune-of-vitality' && y===547) continue;
        if(slots.some(s=>s.X===x && s.Y===y)) throw Error('Overlapping slot '+label);
        slots.push({X:x,Y:y,Size:size,Name:names.get(norm(label))??label,Variant:variant});
    }
}
writeFileSync('Loot/Slots.json',JSON.stringify({Tabs,Market},null,1)+'\n');
