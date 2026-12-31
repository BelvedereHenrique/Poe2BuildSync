// node Trading/BuildExchange.mjs obj/base_items.json obj/marketflip/fees.html
// base_items from the same RePoE export as Crafting. Currency_Exchange from
// https://poe2db.tw/us/Currency_Exchange. Keep only item identifiers and numeric fees.
import { readFileSync, writeFileSync } from 'node:fs';
const items = JSON.parse(readFileSync(process.argv[2], 'utf8'));
const html = readFileSync(process.argv[3], 'utf8');
const fees = new Map([...html.matchAll(/>([^<>]+)<\/a><span>(\d+)<\/span>/g)].map(m => [m[1], Number(m[2])]));
if (fees.size < 700 || !fees.has('Divine Orb')) throw new Error('Check exchange data format');
const ids = {
  'Metadata/Items/SoulCores/IdolBat': 'Bat Idol',
  'Metadata/Items/Currency/CurrencyConquerorsSanguarEssence': 'Essence of the Sanguar',
  'Metadata/Items/Currency/CurrencyConquerorsBloodboundEssence': 'Bloodbound Essence'
};
for (const [id, item] of Object.entries(items))
  if (fees.has(item.name)) ids[id] = item.name;
const rows = Object.keys(ids).sort().map(k => JSON.stringify([k, ids[k], fees.get(ids[k])]));
writeFileSync(new URL('./ExchangeItems.json', import.meta.url), '[\n'+ rows.join(',\n') + '\n]\n');
