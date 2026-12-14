// node import-loot-index.mjs maps.json items_ru.json (Tarkov.dev regular snapshot)
import fs from 'node:fs';
const read = file => JSON.parse(fs.readFileSync(file, 'utf8')).data;
const world = read(process.argv[2]).maps;
const names = read(process.argv[3]);
const catalog = fs.readFileSync(new URL('../maps/catalog.txt', import.meta.url), 'utf8').trim();
const codes = new Map(), rows = [];
for (const line of catalog.split(/\r?\n/)) {
    const [key] = line.split('|');
    const map = Object.values(world).find(m => m.normalizedName === key);
    if (!map) throw Error(key);
    for (const {position,items} of map.lootLoose) {
        const ids = [];
        for (const id of new Set(items)) {
            if (!names[id+' Name']) continue;
            if (!codes.has(id)) codes.set(id, codes.size);
            ids.push(codes.get(id));
        }
        if (!ids.length) continue;
        const coords = [position.x,position.y,position.z].map(x => x.toFixed(2));
        rows.push([key,...coords,ids.join(',')].join('\t'));
    }
}
const header = Array.from(codes, ([id,code]) =>
    ['I', code, names[id+' Name'], names[id+' ShortName'] || '',id].join('\t'));
fs.writeFileSync(new URL('../maps/loose.tsv', import.meta.url), [...header,...rows,''].join('\n'));
console.log(header.length+' names, '+rows.length+' positions');
