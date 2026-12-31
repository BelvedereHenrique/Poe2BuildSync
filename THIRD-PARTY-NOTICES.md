# Third-party notices

## Campaign

The English route in Campaign/Route.json and area catalogue in Campaign/Areas.json are adapted from Lailloken’s Exile UI [default PoE2 guide](https://github.com/Lailloken/Exile-UI/blob/70709745a98eb0388ba963413ddf69607ef3586b/data/english/%5Bleveltracker%5D%20default%20guide%202.json) and [areas](https://github.com/Lailloken/Exile-UI/blob/70709745a98eb0388ba963413ddf69607ef3586b/data/english/%5Bleveltracker%5D%20areas%202.json). Its client log reader and leveling tracker informed the log event patterns and campaign XP estimate. The Exile UI MIT license below applies.

## Trial of the Sekhemas

The altar geometry, English relic effect patterns and floor sampling positions use [Lailloken's Exile UI](https://github.com/Lailloken/Exile-UI/blob/70709745a98eb0388ba963413ddf69607ef3586b/modules/sanctum.ahk) and its [PoE2 relic dictionary](https://github.com/Lailloken/Exile-UI/blob/70709745a98eb0388ba963413ddf69607ef3586b/data/english/%5Bsanctum%5D%20relics%202.json) as references. The Exile UI MIT license below also applies to these inputs.

## Stash and Runic Remnant tools

Waymark uses [Tesseract for .NET 5.2.0](https://github.com/charlesw/tesseract) by Charles Weld, [Tesseract OCR](https://github.com/tesseract-ocr/tesseract) and its unmodified [fast English model 4.1.0](https://github.com/tesseract-ocr/tessdata_fast/tree/4.1.0) under the [Apache License 2.0](Loot/ocr/LICENSE.txt). The native libraries include [Leptonica](Loot/ocr/leptonica-license.txt).

The fixed stash slot positions in Loot/Slots.json are adapted from [Lailloken's Exile UI](https://github.com/Lailloken/Exile-UI/blob/70709745a98eb0388ba963413ddf69607ef3586b/data/global/%5Bstash-ninja%5D%20tabs%202.json). The following license applies.

MIT License

Copyright (c) 2022 Lailloken

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

## Item catalog

Item names and image URL metadata are loaded from the [Exiled Exchange 2 item catalog](https://github.com/Kvan7/Exiled-Exchange-2/blob/a025aebee21c7cda8076186806df482bba791204/renderer/public/data/en/items.ndjson).
The following license applies to the upstream project. The inventory artwork is © Grinding Gear Games and is loaded from its CDN.
Poe2BuildSync is independently developed and has no affiliation with or endorsement from Grinding Gear Games.

## Exiled Exchange 2

The alternative modifier descriptions and identifiers in `Crafting/UniqueTradeAliases.json` were derived from the [English trade stat mappings](https://github.com/Kvan7/Exiled-Exchange-2/blob/a025aebee21c7cda8076186806df482bba791204/renderer/public/data/en/stats.ndjson).

MIT License

Copyright (c) 2020 Alexander Drozdov

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

## Exile UI

The drop categories in `Crafting/InspectData.json` are derived from [Exile UI's PoE2 drop table](https://github.com/Lailloken/Exile-UI/blob/70709745a98eb0388ba963413ddf69607ef3586b/data/global/item%20drop-tiers%202.json). Standard unique names and base associations use the Exiled Exchange 2 index above.

MIT License

Copyright (c) 2022 Lailloken

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

## Market Flip

Market Flip uses [GGG Currency Exchange history](https://www.pathofexile.com/developer/docs/reference#currencyexchange) and [poe.ninja economy data](https://poe.ninja/docs/api). Both reflect historical trades. Trading/BuildExchange.mjs joins RePoE item names and identifiers with per-unit gold costs from [PoE2DB Currency Exchange](https://poe2db.tw/us/Currency_Exchange). These costs are estimates and may change with a game update.

## RePoE PoE2 crafting data

The trade stat class mapping is derived from the [Path of Building PoE 2 v0.27.0 data export](https://repoe-fork.github.io/pob-data/poe2/).
It records concrete item classes from QueryMods for labels that share a normalized description in TradeSiteStats.
Searches still check those IDs against the current trade catalog before submitting them.

The embedded armour catalogs, unmodified equipment baselines and Iron Rune values are derived from base_items.json, mods.json and augments.json.
These files match the [MIT-licensed RePoE revision](https://github.com/repoe-fork/poe2/tree/6e752dda80a771424015c815def302642758bf30/data).
Game content remains the property of Grinding Gear Games. The upstream license follows verbatim.

Copyright <YEAR> <COPYRIGHT HOLDER>

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the “Software”), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED “AS IS”, WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
