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
    $obj=$q.objectives|Where-Object {!$used[$_.id] -and $tr[$_.description] -eq $desc}|Select-Object -First 1
    if(!$obj){continue}
    $used[$obj.id]=$true
    $matched++
    $n=$null
    $kind='item'
    $qty=[Math]::Max(1,[int]$obj.count)
    switch($obj.type){
        'mark' {$n=$items[$obj.markerItem+' Name']}
        'plantItem' {$n=($obj.items|ForEach-Object {$items["$_ Name"]}|Where-Object {$_}) -join ' / '}
        'plantQuestItem' {$kind='quest';$n=$desc}
        'useItem' {$n=($obj.useAny|ForEach-Object {$items["$_ Name"]}|Where-Object {$_}) -join ' / '}
        'shoot' {
            if($obj.wearing.Count){
                $kind='gear';$qty=1
                $n=($obj.wearing|ForEach-Object {($_ | ForEach-Object {$items[$_.id+' Name']}) -join ' + '}|Where-Object {$_}|Select-Object -Unique) -join ' / '
                if($n.Length -gt 210){$n='Проверить экипировку по условию задания'}
            }
        }
    }
    if(!$n){continue}
    $locations=@($f[3] -split ',' | Where-Object {$_ -in $maps})
    if(!$f[3]){$locations=@('*')}
    foreach($loc in $locations){$out.Add("P|$id|$idx|$loc|$kind|$qty|$n")}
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
