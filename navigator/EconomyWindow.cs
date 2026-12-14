using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace TarkovMinimap
{
    internal sealed class EconomyWindow : Form
    {
        private readonly Market data;
        private readonly Action<LootIndex.Item> onMap;
        private readonly BoardList left=new BoardList(),right=new BoardList();
        private readonly FieldButton[] tabs=new FieldButton[5];
        private readonly FieldButton sort,refresh,primary,secondary;
        private readonly TextBox search=new TextBox {BackColor=FieldTheme.Surface,ForeColor=FieldTheme.Sand,
            BorderStyle=BorderStyle.None,Font=Design.Body,AccessibleName="Поиск по названию"};
        private readonly Panel finder=new Panel {BackColor=FieldTheme.Surface};
        private readonly ContextMenuStrip choices=new ContextMenuStrip {Renderer=new FieldMenu(),Font=Design.Body};
        private readonly NumericUpDown collected=new NumericUpDown {Minimum=0,Maximum=Int32.MaxValue,
            ThousandsSeparator=true,BackColor=FieldTheme.Surface,ForeColor=Design.Mist,Font=Design.Head};
        private readonly Label heading,summary,price,details,status,caption;
        private readonly Timer timer=new Timer {Interval=60000};
        private readonly string[] filters=new string[5];
        private readonly object[] selection=new object[5];
        private readonly string[] sortNames={"За ячейку","По цене","По имени","С точками"};
        private int tab,order,limit=60;
        private bool changing;
        private LootIndex.Item item;
        private Market.Project project;
        private Market.Need need;
        private List<Market.Need> needs;
        private const int PaddingX=20;
        private static readonly Color Green=Design.Mist,Gold=Design.Amber;

        public EconomyWindow(Market market,Action<LootIndex.Item> locate)
        {
            data=market;onMap=locate;
            Design.Window(this);
            Text="Азимут   /   Лут и экономика";
            StartPosition=FormStartPosition.CenterParent;
            AutoScaleMode=AutoScaleMode.None;
            MinimumSize=new Size(880,570);Size=new Size(1100,738);
            DoubleBuffered=true;KeyPreview=true;
            string[] names={"Цены","Избранное","Убежище","Задания","Список"};
            for(int i=0;i<tabs.Length;i++)
            {
                int page=i;
                tabs[i]=Button(names[i],delegate {ShowTab(page);});
            }
            refresh=Button("Обновить цены",delegate {data.Refresh(true);});
            sort=Button(sortNames[0],delegate {
                order=(order+1)%sortNames.Length;
                selection[tab]=null;Rebuild(true);
            });
            var clear=new FieldButton {Glyph="clear",AccessibleName="Очистить"};
            clear.Click+=delegate {search.Clear();search.Focus();};
            finder.Controls.AddRange(new Control[]{search,clear});
            finder.Resize+=delegate {search.SetBounds(36,9,finder.Width-76,22);clear.SetBounds(finder.Width-34,1,33,33);};
            finder.Paint+=delegate(object sender,PaintEventArgs e) {
                e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Design.Glyph(e.Graphics,"search",10,8,Gold);
            };
            finder.Click+=delegate {search.Focus();};
            search.TextChanged+=delegate {if(!changing){selection[tab]=null;limit=60;Rebuild(true);}};
            Controls.AddRange(new Control[]{finder,left,right,collected});
            heading=TextBlock(Design.Head,FieldTheme.Sand);
            summary=TextBlock(Design.Strong,FieldTheme.Quiet);
            price=TextBlock(Design.Head,Green);
            details=TextBlock(Design.Body,FieldTheme.Quiet);
            caption=TextBlock(Design.Strong,Gold);
            status=TextBlock(Design.Body,FieldTheme.Quiet);
            primary=Button("",delegate {
                if(project!=null) data.Toggle(project);
                else if(item!=null) data.Star(item);
            });
            secondary=Button("На карте",delegate {
                if(need!=null){data.Collect(need,(int)collected.Value);return;}
                Locate();
            });
            secondary.BackColor=Gold;
            KeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.KeyCode==Keys.F && e.Control){search.Focus();search.SelectAll();e.SuppressKeyPress=true;}
                if(e.KeyCode==Keys.Escape){if(search.TextLength>0) search.Clear();else Close();e.SuppressKeyPress=true;}
            };
            Resize+=delegate {Arrange();};
            data.Changed+=Reload;
            timer.Tick+=delegate {data.Refresh(false);};
            Shown+=delegate {timer.Start();data.Refresh(false);};
            ShowTab(0);
        }

        private void Locate()
        {
            if(item==null || item.Spots.Count==0) return;
            var target=item;
            Close();onMap(target);
        }

        public void ShowItem(LootIndex.Item target)
        {
            if(tab!=0) ShowTab(0);
            changing=true;search.Text=target.Name;search.Select(0,0);changing=false;
            selection[0]=target;order=0;limit=60;Rebuild(true);
        }

        private Label TextBlock(Font font,Color color)
        {
            var label=new Label {Font=font,ForeColor=color,AutoEllipsis=true,UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft};
            Controls.Add(label);return label;
        }
        private FieldButton Button(string text,Action action)
        {
            var b=new FieldButton {Text=text};
            b.Click+=delegate {action();};Controls.Add(b);return b;
        }
        private void Arrange()
        {
            if(WindowState==FormWindowState.Minimized) return;
            int w=ClientSize.Width,h=ClientSize.Height;
            int x=PaddingX,half=(w-60)/2,r=x+half+20,rw=w-r-20;
            int unit=Math.Min(139,(w-202)/5);
            for(int i=0;i<tabs.Length;i++) tabs[i].SetBounds(x+i*unit,17,unit-6,36);
            refresh.SetBounds(w-174,17,154,36);
            finder.SetBounds(x,72,half-(tab<2?134:0),35);
            sort.SetBounds(x+half-126,72,126,35);
            summary.SetBounds(x,111,half,32);
            left.SetBounds(x,147,half,h-211);
            heading.SetBounds(r,66,rw,52);
            price.SetBounds(r,119,rw,35);
            details.SetBounds(r,157,rw,60);
            caption.SetBounds(r,222,rw,26);
            right.SetBounds(r,251,rw,h-369);
            int b=need==null?(rw-8)/2:(rw-16)/3;
            primary.SetBounds(r,h-105,b,37);
            collected.SetBounds(r+b+8,h-104,b,36);
            secondary.SetBounds(w-20-b,h-105,b,37);
            status.SetBounds(x,h-50,w-40,36);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using(var line=new Pen(Design.Line))
            {
                e.Graphics.DrawLine(line,20,61,ClientSize.Width-20,61);
                e.Graphics.DrawLine(line,20,ClientSize.Height-57,ClientSize.Width-20,ClientSize.Height-57);
            }
        }

        private void ShowTab(int n)
        {
            filters[tab]=search.Text;
            tab=n;limit=60;
            changing=true;search.Text=filters[n]??"";changing=false;
            Rebuild(true);
        }
        private void Reload(){Rebuild(false);}
        private void Rebuild(bool reset)
        {
            needs=data.Shopping();
            tabs[4].Text="Список · "+needs.Count(n=>n.Left>0);
            for(int i=0;i<tabs.Length;i++)
            {
                tabs[i].ForeColor=tab==i?Gold:FieldTheme.Quiet;
                tabs[i].BackColor=tab==i?Design.Selection:FieldTheme.Surface;
            }
            sort.Visible=tab<2;sort.Text=sortNames[order];
            refresh.Enabled=!data.Busy;
            refresh.Text=data.Busy?"Обновление…":"Обновить цены";
            status.Text="Tarkov.dev   /   PvP   ·   "+data.Status+"     ·     Минимум на момент сканирования, без комиссии.     Ctrl+F — поиск";
            var rows=new List<BoardRow>();
            string term=LootIndex.Normalize(search.Text);
            item=null;project=null;need=null;
            if(tab<2)
            {
                var source=data.Index.Catalog.Values.Where(i=>(tab==0 || data.Stars.Contains(i.Id)) && i.Terms.Contains(term));
                if(order==3) source=source.Where(i=>i.Spots.Count>0);
                if(term.Length>0)
                {
                    var exact=source.Where(i=>LootIndex.Normalize(i.Short)==term || LootIndex.Normalize(i.Name)==term).ToList();
                    if(exact.Count>0) source=exact;
                }
                var result=source.OrderByDescending(i=>order==0 || order==3?i.SlotValue:order==1?i.Price.Value:0)
                    .ThenBy(i=>i.Name).ToList();
                summary.Text="Найдено "+result.Count+"    /    ★ "+data.Stars.Count+"    ·    Звезда закрепляет на карте";
                item=selection[tab] as LootIndex.Item;
                if(item==null || !result.Contains(item)) item=result.FirstOrDefault();
                foreach(var candidate in result.Take(limit))
                {
                    var hit=candidate;
                    var row=ItemRow(hit,delegate {selection[tab]=hit;Rebuild(false);});
                    row.Selected=item==hit;
                    rows.Add(row);
                }
                if(result.Count>limit) rows.Add(new BoardRow {Title="Показать ещё",Badge="+",Open=delegate {limit+=60;Rebuild(false);}});
            }
            else if(tab==2 || tab==3)
            {
                var projects=data.Projects.Where(p=>p.Quest==(tab==3) && LootIndex.Normalize(p.Label).Contains(term))
                    .OrderBy(p=>p.Quest?int.Parse(p.Level):0).ThenBy(p=>p.Label).ToList();
                summary.Text="Выбрано "+projects.Count(p=>data.Selected.Contains(p.Id))+" из "+projects.Count+"    ·    Галочка добавляет в список";
                project=selection[tab] as Market.Project;
                if(project==null || !projects.Contains(project)) project=projects.FirstOrDefault();
                foreach(var candidate in projects)
                {
                    var p=candidate;
                    rows.Add(new BoardRow {Title=p.Title,Meta="УР. "+p.Level+"    /    ПОЗИЦИЙ "+p.Parts.Count,
                        Checked=data.Selected.Contains(p.Id),Selected=project==p,Toggle=delegate {data.Toggle(p);},
                        Open=delegate {selection[tab]=p;Rebuild(false);}});
                }
            }
            else
            {
                var result=needs.Where(n=>n.Item.Terms.Contains(term)).ToList();
                need=result.Find(n=>n.Key==selection[tab] as string)??result.FirstOrDefault();
                if(need!=null) item=need.Item;
                double budget=needs.Where(n=>!n.Raid && n.Item.Price.Value>0).Sum(n=>(double)n.Left*n.Item.Price.Value);
                summary.Text="Осталось позиций "+needs.Count(n=>n.Left>0)+"   ·   К покупке ≈ "+Market.Rubles(budget);
                foreach(var candidate in result)
                {
                    var current=candidate;
                    rows.Add(new BoardRow {Title=current.Item.Name,Selected=current==need,
                        Meta=Progress(current),Detail=current.Raid?"Требуется отметка «Найдено в рейде»":current.Item.PriceLine,
                        Checked=current.Left==0,Toggle=delegate {data.Collect(current,current.Left==0?0:current.Count);},
                        Open=delegate {selection[tab]=current.Key;Rebuild(false);}});
                }
            }
            if(rows.Count==0) rows.Add(new BoardRow {Title=term!=""?"Совпадений нет":tab==1?"Избранное пусто":"Список пуст",
                Detail=term!=""?"Попробуйте другое название.":tab==1?"Нажмите звезду рядом с предметом.":"Выберите улучшения убежища или задания."});
            left.SetItems(rows,reset);
            ShowDetails(reset);Arrange();
        }

        private static string Progress(Market.Need n)
        {
            return "Собрано "+Math.Min(n.Count,n.Have)+" / "+n.Count+"    ·    осталось "+n.Left;
        }
        private BoardRow ItemRow(LootIndex.Item hit,Action open)
        {
            return new BoardRow {Title=hit.Name,Meta=hit.PriceLine,
                Detail=hit.Width+" × "+hit.Height+(hit.Spots.Count==0?"    ·    без точек":"    ·    карт "+hit.Spots.Count),
                Toggle=delegate {data.Star(hit);},Star=true,Checked=data.Stars.Contains(hit.Id),Open=open};
        }

        private void ShowDetails(bool reset)
        {
            var rows=new List<BoardRow>();
            primary.Visible=project!=null || item!=null;
            collected.Visible=need!=null;
            secondary.Visible=item!=null;
            if(project!=null)
            {
                var p=project;
                heading.Text=p.Label;
                price.Text=p.Parts.Count+" поз.   /   "+p.Parts.Count(r=>r.Raid)+" с отметкой рейда";
                details.Text="Для списка выберите нужные уровни или задания. Если есть несколько вариантов сдачи, нажмите на строку для выбора.";
                caption.Text="ТРЕБУЕТСЯ";
                primary.Text=data.Selected.Contains(p.Id)?"Убрать из списка":"В список";
                foreach(var requirement in p.Parts)
                {
                    var part=requirement;
                    var hit=data.Choice(part);
                    var row=ItemRow(hit,delegate {
                        if(part.Options.Count==1) ShowItem(hit);
                        else Alternatives(part);
                    });
                    row.Title=part.Count+" × "+hit.Name;
                    row.Detail=(part.Raid?"Найдено в рейде":"Без ограничения")+
                        (part.Options.Count>1?"   ·   выбрать из "+part.Options.Count+"\n"+part.Description:"");
                    rows.Add(row);
                }
            }
            else if(item!=null)
            {
                var target=item;
                heading.Text=item.Name;
                price.Text=item.PriceLine;
                primary.Text=data.Stars.Contains(item.Id)?"★ В избранном":"☆ В избранное";
                secondary.Enabled=need!=null || item.Spots.Count>0;
                secondary.Text=need!=null?"Сохранить":item.Spots.Count>0?"На карте":"Нет точек";
                if(need!=null)
                {
                    collected.Maximum=need.Count;
                    collected.Value=Math.Min(need.Count,need.Have);
                    details.Text=Progress(need)+"\nУкажите собранное количество в поле внизу и нажмите «Сохранить».";
                    caption.Text=need.Raid?"НАЙДЕНО В РЕЙДЕ":"ДЛЯ ВЫБРАННЫХ ЦЕЛЕЙ";
                    if(item.Spots.Count>0) rows.Add(new BoardRow {Title="Показать на карте",Open=Locate});
                    foreach(var text in need.Sources) rows.Add(new BoardRow {Title=text});
                    status.Text="Сумма учитывает только недостающие предметы с ценой без требования «Найдено в рейде».";
                }
                else
                {
                    details.Text="Размер "+item.Width+" × "+item.Height+"   ·   "+(item.Width*item.Height)+" яч.    /    Средняя за сутки "+
                        (item.Price.Average>0?Market.Rubles(item.Price.Average):"—")+"\nСканирование · "+item.Price.Time;
                    caption.Text="ГДЕ ПОНАДОБИТСЯ";
                    foreach(var candidate in data.Projects)
                    {
                        var p=candidate;
                        var parts=p.Parts.Where(r=>r.Options.Contains(target)).ToList();
                        if(parts.Count==0) continue;
                        rows.Add(new BoardRow {Title=p.Label,Meta=p.Quest?"ЗАДАНИЕ":"УБЕЖИЩЕ",
                            Detail=String.Join("\n",parts.Select(r=>r.Count+" шт."+(r.Raid?" · найдено в рейде":"")+(r.Options.Count>1?" · один из вариантов":""))),
                            Checked=data.Selected.Contains(p.Id),Toggle=delegate {
                                if(!data.Selected.Contains(p.Id))
                                    foreach(var part in parts.Where(r=>r.Options.Count>1)) data.Choose(part,target);
                                data.Toggle(p);
                            },
                            Open=delegate {var n=p.Quest?3:2;selection[n]=p;filters[n]="";ShowTab(n);}});
                    }
                    if(rows.Count==0) rows.Add(new BoardRow {Title="Нет известных требований",Detail="В базе учитываются материалы для строительства и предметы для передачи торговцам."});
                }
            }
            else heading.Text=price.Text=details.Text=caption.Text="";
            right.SetItems(rows,reset);
        }

        private void Alternatives(Market.Requirement part)
        {
            while(choices.Items.Count>0) choices.Items[0].Dispose();
            foreach(var option in part.Options.OrderBy(i=>i.Name))
            {
                var hit=option;
                var entry=new ToolStripMenuItem(hit.Name){Checked=hit==data.Choice(part)};
                entry.Click+=delegate {data.Choose(part,hit);};
                choices.Items.Add(entry);
            }
            choices.Show(Cursor.Position);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                data.Changed-=Reload;
                timer.Dispose();choices.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
