# Offline enrichment for the embedded quest snapshot. Run with PowerShell 7.
param([string]$SourcePrefix=(Join-Path $env:TEMP 'azimut-plan-'))
$ErrorActionPreference='Stop'
function Read-AzData($name) {
    (Get-Content ($SourcePrefix+$name+'.json') -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable).data
}
$tasks=(Read-AzData tasks).tasks
$tr=Read-AzData tasks_ru
$world=Read-AzData maps
$ru=Read-AzData maps_ru
$items=Read-AzData items_ru
# Emit one checklist row per required slot. Only split alternative outfits
# when the data contains every combination of the individual slots.
function Get-AzOutfit($taskId,$sets) {
    if(!$sets.Count){return}
    # These two descriptions explicitly require BOTH items despite the
    # snapshot representing them as two separate single-item alternatives.
    if($taskId -in '65734c186dc1e402c80dc19e','666314b4d7f171c4c20226c3'){
        foreach($set in $sets){foreach($piece in $set){$items[$piece.id+' Name']}}
        return
    }
    $slots=$sets[0].Count
    $combinations=@($sets|ForEach-Object {($_.id -join ',')}|Sort-Object -Unique)
    $possible=1
    $lines=for($i=0;$i -lt $slots;$i++){
        $ids=@($sets|ForEach-Object {$_[$i].id}|Sort-Object -Unique)
        $possible*=$ids.Count
        $suffix=if($ids.Count -gt 6){' ShortName'}else{' Name'}
        ($ids|ForEach-Object {$items[$_+$suffix] ?? $items[$_+' Name']}|Select-Object -Unique) -join ' / '
    }
    if($possible -eq $combinations.Count -and !($sets|Where-Object {$_.Count -ne $slots})){
        $lines
    }else{
        ($sets|ForEach-Object {($_ | ForEach-Object {$items[$_.id+' Name']}) -join ' + '}|Select-Object -Unique) -join ' / '
    }
}
$root=Split-Path $PSScriptRoot
$maps=Get-Content "$root/maps/catalog.txt" -Encoding utf8 | ForEach-Object {($_ -split '\|')[0]}
function Get-AzLocation($id) {
    if(!$id){return}
    $n=$world.maps[$id].normalizedName
    if($n -eq 'night-factory'){return 'factory'}
    if($n -eq 'ground-zero-21'){return 'ground-zero'}
    if($n -in $maps){return $n}
}
$out=[Collections.Generic.List[string]]::new()
$doorKeys=@{}
$matched=0
foreach($line in Get-Content "$root/navigator/quests.txt" -Encoding UTF8){
    $f=$line.Split([char]9)
    if($f[0] -eq 'Q'){
        $id=$f[1]
        $q=$tasks[$id]
        $idx=-1
        $used=@{}
        foreach($set in $q.neededKeys){
            $loc=Get-AzLocation $set.map
            if(!$loc){continue}
            foreach($key in $set.keys){
                $n=$items["$key Name"]
                if($n){
                    $out.Add("P|$id|-1|$loc|key|1|$n")
                    $doorKeys["$loc|$key"]=$n
                }
            }
        }
    }
    if($f[0] -ne 'O'){continue}
    $idx++
    $desc=$f[2] -replace '^\(Необязательно\) ',''
    $obj=$q.objectives|Where-Object {!$used[$_.id] -and ($tr[$_.description] -replace '\s+',' ') -eq $desc}|Select-Object -First 1
    if(!$obj){continue}
    $used[$obj.id]=$true
    $matched++
    $n=$null
    $kind='item'
    $qty=[Math]::Max(1,[int]$obj.count)
    switch($obj.type){
        'mark' {$kind='marker';$n=$items[$obj.markerItem+' Name']}
        'plantItem' {
            $kind='plant'
            $suffix=if($obj.items.Count -gt 4){' ShortName'}else{' Name'}
            $n=($obj.items|ForEach-Object {$items[$_+$suffix] ?? $items["$_ Name"]}|Where-Object {$_}|Select-Object -Unique) -join ' / '
        }
        'plantQuestItem' {$kind='plant';$n=$tr[$obj.questItem+' Name'] ?? $desc}
        'useItem' {$n=($obj.useAny|ForEach-Object {$items["$_ Name"]}|Where-Object {$_}) -join ' / '}
        'shoot' {
            if($obj.wearing.Count){
                $kind='gear';$qty=1
                $n=Get-AzOutfit $id $obj.wearing
            }
        }
    }
    if(!$n){continue}
    $locations=@($f[3] -split ',' | Where-Object {$_ -in $maps})
    if(!$f[3]){$locations=@('*')}
    foreach($loc in $locations){
        foreach($piece in $n){if($piece){$out.Add("P|$id|$idx|$loc|$kind|$qty|$piece")}}
    }
}
"Matched $matched objective descriptions"
foreach($map in $world.maps.Values){
    $loc=$map.normalizedName
    if($loc -notin $maps){continue}
    foreach($lock in $map.locks){
        $pos=$lock.position
        $name=$doorKeys["$loc|$($lock.key)"]
        if($name -and $name -ne 'Ключ от выхода с Завода'){
            $out.Add("D|$loc|$($pos.x)|$($pos.z)|$name")
        }
        $containers=@{}
        $loose=@{}
        foreach($c in $map.lootContainers){
            $p=$c.position
            if([Math]::Abs($p.y-$pos.y) -gt 2.4 -or [Math]::Pow($p.x-$pos.x,2)+[Math]::Pow($p.z-$pos.z,2) -gt 49){continue}
            $n=$ru[$c.lootContainer+' Name']
            if($n){$containers[$n]=$true}
        }
        foreach($c in $map.lootLoose){
            $p=$c.position
            if([Math]::Abs($p.y-$pos.y) -gt 2.4 -or [Math]::Pow($p.x-$pos.x,2)+[Math]::Pow($p.z-$pos.z,2) -gt 49){continue}
            foreach($it in $c.items){
                $n=$items["$it Name"]
                if($n -match '^(Видеокарта|Флеш-накопитель|Газоанализатор|Биткоин|Светодиодный|Офтальмоскоп|Золот|Процессор|Аптечка|Антибиотик|Инъектор|Шприц|Дефибриллятор|Статуэтка|Цепочка|Кольцо|Часы |Сахар|Ноутбук|Бутылка|Аккумулятор|Термометр|Ваза|Картина|Морфин|Обезболивающее|Комплект медицинских|Портативный|Кофе|Разведданные|Папка|Ключ |Ключ-карта|Плата|Электрич|Мультиметр|Светильник|Провода|Пачка |Печатная плата|Оперативная память|Блок питания|Баллон|Медицинск|Лабораторн|Переносной|Военный COFDM|Светодиод|Анализатор|Роликов|Электродвигатель|Спрей|Стерильн|LEDX|Физраствор)'){
                    if($n.Length -lt 50){$loose[$n]=$true}
                }
            }
        }
        $a=($containers.Keys|Sort-Object|Select-Object -First 3) -join ', '
        $b=($loose.Keys|Sort-Object|Select-Object -First 3) -join ', '
        if($a -or $b){$out.Add("L|$loc|$($pos.x)|$($pos.z)|$a|$b")}
    }
}
$out | Sort-Object -Unique | Set-Content "$root/maps/briefing.txt" -Encoding utf8
$out|Group-Object {$_.Substring(0,1)}|Select-Object Count,Name
