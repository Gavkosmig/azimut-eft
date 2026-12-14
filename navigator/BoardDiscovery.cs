using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal sealed partial class RaidBoard
    {
        private readonly Panel finder=new Panel {BackColor=FieldTheme.Surface};
        private readonly TextBox query=new TextBox {BorderStyle=BorderStyle.None,Font=Design.Body,
            BackColor=FieldTheme.Surface,ForeColor=FieldTheme.Sand,AccessibleName="Поиск предметов по названию"};
        private FieldButton nextSpot,allSpots;
        private LootIndex index;
        private int spotIndex=-1;
        private bool editing;
        private static readonly Color Lilac=Color.FromArgb(224,167,255);

        private void SetupSearch()
        {
            nextSpot=Button("Следующая","focus",delegate {FindSpot(true);});
            allSpots=Button("Все точки","square",delegate {FindSpot(false);});
            var clear=new FieldButton {Glyph="clear",AccessibleName="Сбросить поиск"};
            finder.Controls.AddRange(new Control[]{query,clear});
            Controls.Add(finder);
            finder.Resize+=delegate {
                query.SetBounds(34,8,finder.Width-76,20);
                clear.SetBounds(finder.Width-34,1,33,32);
            };
            finder.Paint+=delegate(object sender,PaintEventArgs e) {
                e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Design.Glyph(e.Graphics,"search",8,8,Design.Amber);
            };
            finder.Click+=delegate {query.Focus();};
            clear.Click+=delegate {query.Clear();query.Focus();};
            query.TextChanged+=delegate {
                if(editing) return;
                Highlight(null);
                Fill(true);
            };
            KeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.Control && e.KeyCode==Keys.F) OpenTab(4);
                else if(tab==4 && e.KeyCode==Keys.Escape && query.TextLength>0) query.Clear();
                else if(tab==4 && query.Focused && e.KeyCode==Keys.Enter)
                {
                    if(source.SearchItem==null)
                    {
                        var first=Matches().FirstOrDefault();
                        if(first!=null) ChooseItem(first);
                    }
                    else FindSpot(true);
                }
                else return;
                e.SuppressKeyPress=true;
            };
        }

        private void OpenTab(int n)
        {
            tab=n;
            if(tab==4) source.Market.Refresh(false);
            Fill(true);
            if(tab==4){query.Focus();query.SelectAll();}
        }

        private bool UseLocation(MapData destination)
        {
            if(destination==source.Map) return true;
            if((source.LastFix!=null || source.Extracts.Sampled) &&
                MessageBox.Show(this,"Переход на карту «"+destination.Name+"» сбросит спавн и путь текущего рейда. Продолжить?",
                    "Смена локации",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return false;
            select(destination);
            return true;
        }

        private void FillRanking(List<BoardRow> rows)
        {
            var scores=LocationRanking.Rank(locations,source.Quests,notes);
            summary.Text=scores.Count==0?"Подбор локации":"Лучший выбор · "+scores[0].Map.Name;
            sub.Text="Сначала карты с большим числом заданий. При равенстве выше карты с большим числом обязательных целей.";
            hint.Text="Нажмите на локацию, чтобы открыть план. Учитываются оставшиеся пункты с привязкой к карте.";
            if(scores.Count==0)
            {
                rows.Add(new BoardRow {Title=source.Quests.Active.Count==0?"Выберите задания":"Нет целей с привязкой к картам",
                    Detail="Откройте журнал и включите отслеживание.",Badge="+",Open=delegate {journal.PerformClick();}});
                return;
            }
            int position=0;
            foreach(var score in scores)
            {
                var placeInfo=score;
                rows.Add(new BoardRow {Title=score.Map.Name+(score.Map==source.Map?"  ·  открыта":""),
                    Badge=(++position).ToString(),Accent=position==1?Design.Amber:Design.Mist,
                    Meta="Заданий "+score.Names.Count+"   /   целей "+score.Objectives+"   /   с меткой "+score.Marked,
                    Detail=String.Join(", ",score.Names),
                    Open=delegate {if(UseLocation(placeInfo.Map)) OpenTab(0);}});
            }
        }

        private IEnumerable<LootIndex.Item> Matches()
        {
            if(query.Text.Trim().Length!=0) return index.Find(query.Text,source.Map.Key);
            return new[]{"GPU","LEDX","0.2BTC","Разведданные","Тетриз","Флешка","SSD","Ваза"}
                .Select(s=>index.Find(s,source.Map.Key).FirstOrDefault()).Where(i=>i!=null).Distinct();
        }

        private void FillSearch(List<BoardRow> rows)
        {
            var selected=source.SearchItem;
            if(selected==null)
            {
                var matches=Matches().ToList();
                sub.Text=query.Text.Trim()==""?"Введите название или сокращение. Например, видеокарта, GPU или LEDX.":"Найдено предметов · "+matches.Count;
                hint.Text="Звезда закрепляет предмет на картах. Цены PvP · "+source.Market.Status+".";
                foreach(var hit in matches)
                {
                    var item=hit;
                    rows.Add(new BoardRow {Title=hit.Name,Detail=source.Map.Name+" · точек "+hit.Count(source.Map.Key)+
                        "    /    карт "+hit.Spots.Count,Meta=hit.PriceLine,Accent=Lilac,
                        Star=true,Checked=source.Market.Stars.Contains(hit.Id),Toggle=delegate {source.Market.Star(item);},
                        Open=delegate {ChooseItem(item);}});
                }
                if(rows.Count==0) rows.Add(new BoardRow {Title="Совпадений нет",Detail="Попробуйте часть названия или другое сокращение."});
                return;
            }
            int count=selected.Count(source.Map.Key);
            nextSpot.Enabled=allSpots.Enabled=count>0;
            sub.Text=source.Map.Name+" · "+(count==0?"нет точек в базе":spotIndex<0?"точек "+count:"точка "+(spotIndex+1)+" из "+count);
            if(spotIndex>=0 && spotIndex<count)
            {
                var fix=selected.Spots[source.Map.Key][spotIndex];
                var floor=FloorPlan.Detect(floors,source.Map,fix);
                sub.Text+="\n"+(floor==null?"Высота Y "+fix.Y.ToString("0.0"):"Предположительно · "+floor.Name);
            }
            hint.Text="Сиреневые круги — возможные места. Лут не гарантирован. Esc очищает поиск.";
            rows.Add(new BoardRow {Title=selected.Name,Meta=selected.PriceLine,
                Detail="Сканирование · "+selected.Price.Time,Star=true,Checked=source.Market.Stars.Contains(selected.Id),
                Toggle=delegate {source.Market.Star(selected);},Open=delegate {OpenEconomy();ledger.ShowItem(selected);},Accent=Lilac});
            foreach(var m in locations.Where(m=>selected.Count(m.Key)>0).OrderByDescending(m=>m==source.Map).ThenByDescending(m=>selected.Count(m.Key)))
            {
                var destination=m;
                rows.Add(new BoardRow {Title=m.Name+(m==source.Map?"  ·  открыта":""),
                    Detail="Возможных точек · "+selected.Count(m.Key),Accent=m==source.Map?Lilac:Design.Mist,
                    Open=delegate {if(UseLocation(destination)) FindSpot(false);}});
            }
        }

        private void Highlight(LootIndex.Item item)
        {
            source.SearchItem=view.SearchItem=item;
            spotIndex=-1;
            source.Invalidate();view.Invalidate();
            if(item==null) ShowInfo(null);
        }

        private void ChooseItem(LootIndex.Item item)
        {
            editing=true;
            query.Text=item.Name.Length>33 && item.Short.Length>0?item.Short:item.Name;
            query.Select(0,0);
            editing=false;
            Highlight(item);
            FindSpot(false);
        }

        private void FindSpot(bool step)
        {
            var item=source.SearchItem;
            if(item==null) return;
            List<Fix> spots;
            if(item.Spots.TryGetValue(source.Map.Key,out spots))
            {
                if(view.Extracts.Picking) PickSpawn();
                spotIndex=step?(spotIndex+1)%spots.Count:-1;
                var points=spots.Select(p=>new PointF((float)p.X,(float)p.Z)).ToList();
                view.FocusPoints(step?new List<PointF>{points[spotIndex]}:points,false,true);
                ShowInfo(item.Name+"\n"+(step?String.Format("X {0:0.0}    Z {1:0.0}",spots[spotIndex].X,spots[spotIndex].Z):
                    "Показаны все точки на карте «"+source.Map.Name+"». Близкие точки объединяются при отдалении."));
            }
            else ShowInfo(item.Name+"\nВыберите локацию из списка справа.");
            Fill(true);
        }
    }
}
