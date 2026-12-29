// Offline inputs: https://poe2db.tw/us/Unique_item and the app's cached items-*.ndjson.
// node Tests/PrepareUniqueCatalog.mjs uniques.html items.ndjson fixtures.json
// Point PRICE_CHECK_UNIQUES at fixtures.json and PRICE_CHECK_TEST_CATALOG at
// a trade2/data/stats snapshot. Run the UniqueCatalogAudit test for a JSONL report.
import {existsSync, readFileSync, writeFileSync} from 'node:fs'
import {join} from 'node:path'
import assert from 'node:assert/strict'

const [page, catalog, output, extraDirectory] = process.argv.slice(2)
const [normal, cultivated] = readFileSync(page, 'utf8').split('<h5 class="card-header">Cultivated')
const items = readFileSync(catalog, 'utf8').trim().split('\n').map(line => JSON.parse(line))
const clean = s => s.replace(/<br\s*\/?>/gi, '\n').replace(/<[^>]*>/g, '')
    .replace(/&amp;/g, '&').replace(/&nbsp;/g, ' ').replace(/&#039;|&apos;/g, "'").replace(/&quot;/g, '"').trim()

const list = normal.split('class="uniqueName">').slice(1).map(card => {
    const name = clean(card.split('</span>')[0])
    const base = clean(card.match(/class="uniqueTypeLine">([^<]+)/)[1])
    const type = card.match(/<\/a><\/div><div>([^<]*)/)[1]
    const mods = [...card.matchAll(/<div class="(implicit|explicit|empower)Mod">([\s\S]*?)<\/div>/g)]
        .map(m => [m[1], clean(m[2])])
    assert.ok(mods.length, name)
    return {name, base, type, mods}
})
const expected = [...normal.matchAll(/<h5 class="card-header">\w+ Unique \/(\d+)/g)]
assert.equal(list.length, expected.reduce((sum, m) => sum + Number(m[1]), 0))
assert.ok(list.length > 0)
for (const m of cultivated.matchAll(/>([^<>]+)<\/a><div class="mutatedMods">([\s\S]*?)(?=<div class="col">|$)/g)) {
    const card = list.find(x => x.name === clean(m[1]))
    assert.ok(card, m[1])
    card.mutations = [...m[2].matchAll(/<div class="poe2 mutatedMod"><div>([\s\S]*?)<\/div><\/div>/g)]
        .map(x => ['explicit', clean(x[1].replace(/<\/div><div>/g, '\n'))])
    assert.ok(card.mutations.length)
}
assert.equal(list.filter(x => x.mutations).length, Number(cultivated.match(/\/(\d+)/)[1]))

// Optionally check named items in the icon cache missing from the index.
if (extraDirectory) for (const item of items) {
    const name = item.name
    if (!name || item.namespace !== 'UNIQUE' || list.some(x => x.name === name)) continue
    const slug = name.replaceAll(' ', '_').replaceAll("'", '')
    if (!/^[\w-]+$/.test(slug)) continue
    const path = join(extraDirectory, slug + '.html')
    if (!existsSync(path)) continue
    const box = readFileSync(path, 'utf8').split('<div class="Stats">')[1].split('\n        </div>')[0]
    const type = clean(box.match(/class="property">([^<]+)/)[1]).replace(/^Ezomyte /, '')
    const mods = [...box.matchAll(/<div class="(implicit|explicit)Mod">([\s\S]*?)<\/div>/g)]
        .map(m => [m[1], clean(m[2])])
    assert.ok(mods.length, name)
    list.push({name, base:item.unique.base, type, mods, extra:true})
}

const examples = []
for (const {name, base, type, mods, mutations, extra} of list) {
    const tags = items.find(i => i.name === name && i.unique?.base === base)?.tags ??
        items.find(i => i.name === base)?.tags ?? []
    // Synthetic headers provide local/global context. These are never sent to trade.
    const properties = []
    if (/Bows|Swords|Maces|Staves|Quarterstaves|Daggers|Spears|Crossbows|Talismans/.test(type))
        properties.push('Attacks per Second: 1.5', 'Physical Damage: 5-10')
    if (/Shields|Bucklers/.test(type)) properties.push('Block chance: 30%')
    for (const [tag, prop] of [['str','Armour'], ['dex','Evasion Rating'], ['int','Energy Shield']])
        if (tags.some(t => t.includes(tag) && /armour|shield/.test(t))) properties.push(prop + ': 45')

    for (const [variant, entries] of [[extra ? 'extra' : 'base',mods], ['cultivated',mutations]]) {
        if (!entries) continue
        for (const high of [false,true]) {
            const lines = [], excluded = []
            for (const [source, text] of entries) {
                const rolled = text.replace(/\(([-+]?\d+(?:\.\d+)?)[—–-]([-+]?\d+(?:\.\d+)?)\)/g, (_, a, b) => high ? b : a)
                for (const line of rolled.split('\n').map(s => s.trim()).filter(Boolean)) {
                    if (source === 'empower' || /\[|\(Hidden\)|^Random \d+ Unique Ring Modifiers|^Grants .*random (?:Lesser|Moderate|Greater) Affinity|^Incubating a New Modifier|^Grants Skill:/.test(line))
                        excluded.push(line)
                    else lines.push(line + (source === 'implicit' ? ' (implicit)' : ''))
                }
            }
            const header = ['Item Class: '+type,'Rarity: Unique',name,base,'--------',...properties,'--------','Item Level: 80','--------']
            examples.push({name, base, variant, high, lines, excluded, raw:[...header,...lines].join('\n')})
        }
    }
}
writeFileSync(output, JSON.stringify(examples))
