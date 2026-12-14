// Usage: node tools/import-economy.mjs /path/to/azimut-plan-
// Reads JSON snapshots from https://json.tarkov.dev/regular/ with the supplied local prefix.
import fs from 'node:fs';
const read = name => JSON.parse(fs.readFileSync(process.argv[2]+name+'.json','utf8')).data;
const db=read('items').items, ru=read('items_ru'), stations=read('hideout'), titles=read('hideout_ru');
const tasks=read('tasks').tasks, translations=read('tasks_ru');
const output=[];
function line(...values) {
    output.push(values.map(v=>String(v??'').replace(/[\r\n\t]/g,' ').trim()).join('\t'));
}
for (const item of Object.values(db)) {
    if (!ru[item.name] || !item.width || !item.height) continue;
    line('I',item.id,ru[item.name],ru[item.shortName],item.normalizedName,item.width,item.height,
        item.types.includes('noFlea')?-1:item.lastLowPrice||0,item.lastScan||'',item.avg24hPrice||0);
}
function add(type,group,title,level,ref,count,fir,ids,label) {
    const choices=ids.filter(id=>db[id] && ru[db[id].name] && db[id].width && db[id].height);
    if(!choices.length || count<=0) throw Error('Missing requirement '+ref);
    line(type,group,title,level,ref,count,fir?1:0,choices.join(','),label||'-');
}
for (const a of Object.values(stations)) {
    for(const level of a.levels) for(const r of level.itemRequirements) {
        add('H',level.id,titles[a.name]||a.normalizedName,level.level,r.id,r.count,
            r.attributes?.foundInRaid,[r.item],'');
    }
}
for(const t of Object.values(tasks)) {
    for(const o of t.objectives.filter(o=>o.type==='giveItem' && !o.optional)) {
        add('Q',t.id,translations[t.name]||t.normalizedName,t.minPlayerLevel,o.id,o.count,o.foundInRaid,
            o.items,o.items.length>1?translations[o.description]:'');
    }
}
fs.writeFileSync(new URL('../maps/economy.tsv',import.meta.url),output.join('\n')+'\n');
for(const key of ['I','Q','H']){
    const rows=output.filter(v=>v.startsWith(key+'\t'));
    console.log(key,rows.length,new Set(rows.map(r=>r.split('\t')[1])).size);
}
