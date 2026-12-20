using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ZoneSpawner {
 internal static class MenuTheme {
  internal static readonly Color Background=Color.FromArgb(32,37,34);
  internal static readonly Color Surface=Color.FromArgb(43,48,44);
  internal static readonly Color Raised=Color.FromArgb(54,61,53);
  internal static readonly Color Alternate=Color.FromArgb(48,55,48);
  internal static readonly Color Line=Color.FromArgb(73,84,74);
  internal static readonly Color Border=Color.FromArgb(113,125,110);
  internal static readonly Color Ink=Color.FromArgb(240,241,232);
  internal static readonly Color Muted=Color.FromArgb(184,192,178);
  internal static readonly Color Accent=Color.FromArgb(225,184,122);
  internal static readonly Color Selection=Color.FromArgb(82,73,54);
  internal static readonly Color Positive=Color.FromArgb(168,201,156);
  internal static readonly Color Warning=Color.FromArgb(242,163,141);

  internal static Font Heading(float size){
   var font=new Font("Bahnschrift",size,FontStyle.Bold);
   if(String.Equals(font.FontFamily.Name,"Bahnschrift",StringComparison.OrdinalIgnoreCase))return font;
   font.Dispose();return new Font("Segoe UI",size,FontStyle.Bold);
  }

  internal static void StyleButton(Button button,bool primary=false){
   button.UseVisualStyleBackColor=false;
   button.FlatStyle=FlatStyle.Flat;
   button.FlatAppearance.BorderSize=1;
   button.FlatAppearance.BorderColor=primary?Accent:Border;
   button.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(239,205,153):Color.FromArgb(66,75,63);
   button.FlatAppearance.MouseDownBackColor=primary?Color.FromArgb(199,154,91):Selection;
   button.BackColor=primary?Accent:Raised;
   button.ForeColor=primary?Background:Ink;
   button.Cursor=Cursors.Hand;
  }

  internal static void StyleCombo(ComboBox combo){
   combo.DropDownStyle=ComboBoxStyle.DropDownList;
   combo.FlatStyle=FlatStyle.Flat;
   combo.BackColor=Raised;
   combo.ForeColor=Ink;
   combo.DrawMode=DrawMode.OwnerDrawFixed;
   combo.ItemHeight=Math.Max(24,combo.Font.Height+7);
   combo.DrawItem+=(sender,e)=>{
    bool selected=(e.State&DrawItemState.Selected)!=0;
    using(var background=new SolidBrush(selected?Selection:Raised))e.Graphics.FillRectangle(background,e.Bounds);
    string text=e.Index>=0?combo.GetItemText(combo.Items[e.Index]):combo.Text;
    var bounds=Rectangle.Inflate(e.Bounds,-5,0);
    TextRenderer.DrawText(e.Graphics,text,combo.Font,bounds,Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
    e.DrawFocusRectangle();
   };
  }
 }

 internal sealed class MenuButton:Button {
  protected override void OnPaint(PaintEventArgs e){
   if(Enabled){base.OnPaint(e);return;}
   using(var brush=new SolidBrush(MenuTheme.Surface))e.Graphics.FillRectangle(brush,ClientRectangle);
   using(var pen=new Pen(MenuTheme.Line))e.Graphics.DrawRectangle(pen,0,0,Width-1,Height-1);
   TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,MenuTheme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
  }
 }

 internal sealed class BufferedGrid:DataGridView {
  internal BufferedGrid(){DoubleBuffered=true;}
 }

 internal sealed class MenuTabs:TabControl {
  internal MenuTabs(){
   Appearance=TabAppearance.FlatButtons;
   DrawMode=TabDrawMode.OwnerDrawFixed;
   ItemSize=new Size(116,34);
   Padding=new Point(13,5);
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
   SelectedIndexChanged+=(s,e)=>InvalidateStrip();
   GotFocus+=(s,e)=>InvalidateStrip();LostFocus+=(s,e)=>InvalidateStrip();
  }
  Color StripColor{get{return Parent==null?MenuTheme.Background:Parent.BackColor;}}
  void InvalidateStrip(){
   if(TabCount==0||!IsHandleCreated)return;
   Rectangle strip=GetTabRect(0);
   for(int index=1;index<TabCount;index++)strip=Rectangle.Union(strip,GetTabRect(index));
   strip.Inflate(2,2);Invalidate(strip);
  }
  void PaintTab(Graphics graphics,Rectangle bounds,int index){
   if(index<0||index>=TabPages.Count)return;
   bool selected=index==SelectedIndex;
   var rect=Rectangle.Inflate(bounds,-1,-1);
   if(rect.Width<1||rect.Height<1)return;
   using(var brush=new SolidBrush(selected?MenuTheme.Raised:StripColor))graphics.FillRectangle(brush,rect);
   if(selected)using(var brush=new SolidBrush(MenuTheme.Accent))graphics.FillRectangle(brush,rect.Left,rect.Bottom-3,rect.Width,3);
   TextRenderer.DrawText(graphics,TabPages[index].Text,Font,rect,selected?MenuTheme.Accent:MenuTheme.Muted,
    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
   if(selected&&Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(graphics,Rectangle.Inflate(rect,-3,-4),MenuTheme.Accent,MenuTheme.Raised);
  }
  protected override void OnDrawItem(DrawItemEventArgs e){PaintTab(e.Graphics,e.Bounds,e.Index);}
  protected override void OnPaintBackground(PaintEventArgs e){
   using(var brush=new SolidBrush(StripColor))e.Graphics.FillRectangle(brush,e.ClipRectangle);
  }
  protected override void OnPaint(PaintEventArgs e){
   for(int index=0;index<TabPages.Count;index++){
    Rectangle bounds=GetTabRect(index);
    if(bounds.IntersectsWith(e.ClipRectangle))PaintTab(e.Graphics,bounds,index);
   }
   base.OnPaint(e);
  }
 }

 public sealed partial class SpawnForm {
  static readonly string[] CatalogSortFields={"","Название","Редкость","ID","Вес","Базовая цена","","Калибр","Категория"};
  static readonly CultureInfo Russian=CultureInfo.GetCultureInfo("ru-RU");
  readonly Dictionary<string,int> categoryCounts=new Dictionary<string,int>();
  readonly ToolTip tips=new ToolTip{AutomaticDelay=350,AutoPopDelay=7000,ShowAlways=true};
  readonly Label connectionHint=new Label(),itemMeta=new Label(),itemTrait=new Label(),itemWeight=new Label(),itemPrice=new Label(),emptyCatalog=new Label();
  readonly TextBox itemId=new TextBox();
  readonly List<Button> quantityPresets=new List<Button>();
  TableLayoutPanel catalogCenter;
  Panel artifactContext;
  Button copyCommand;
  RowStyle commandPreviewRow,requestFeedbackRow;

  static Label MenuLabel(string text,Color color,float size=10,FontStyle style=FontStyle.Regular){
   return new Label{Text=text,ForeColor=color,Font=new Font("Segoe UI",size,style),Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Margin=new Padding(0)};
  }

  void BuildWindowLayout(){
   SuspendLayout();
   var shell=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(16,8,16,8)};
   shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   shell.RowStyles.Add(new RowStyle(SizeType.Absolute,60));
   shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   shell.RowStyles.Add(new RowStyle(SizeType.Absolute,24));

   var header=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=2,Margin=new Padding(0)};
   header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,56));
   header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,44));
   header.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
   header.RowStyles.Add(new RowStyle(SizeType.Absolute,24));
   var brand=MenuLabel("Zone Spawner",TextColor);brand.Font=MenuTheme.Heading(23);header.Controls.Add(brand,0,0);
   header.Controls.Add(MenuLabel(CatalogCaption(),MenuTheme.Muted,10),0,1);
   status.Dock=DockStyle.Fill;status.Margin=new Padding(0);status.TextAlign=ContentAlignment.MiddleRight;
   status.Font=new Font("Segoe UI",12,FontStyle.Bold);status.AutoEllipsis=true;status.AccessibleName="Состояние подключения к игре";
   connectionHint.Dock=DockStyle.Fill;connectionHint.Margin=new Padding(0);connectionHint.TextAlign=ContentAlignment.MiddleRight;
   connectionHint.ForeColor=MenuTheme.Muted;connectionHint.AutoEllipsis=true;
   header.Controls.Add(status,1,0);header.Controls.Add(connectionHint,1,1);
   shell.Controls.Add(header,0,0);

   mainTabs.Margin=new Padding(0,4,0,0);mainTabs.Dock=DockStyle.Fill;
   mainTabs.SizeMode=TabSizeMode.Fixed;mainTabs.ItemSize=new Size(161,38);mainTabs.AccessibleName="Разделы Zone Spawner";
   mainTabs.SizeChanged+=(s,e)=>{
    if(mainTabs.TabPages.Count==0)return;
    int width=Math.Min(161,Math.Max(130,(mainTabs.ClientSize.Width-70)/mainTabs.TabPages.Count));
    if(mainTabs.ItemSize.Width!=width)mainTabs.ItemSize=new Size(width,mainTabs.ItemSize.Height);
   };
   shell.Controls.Add(mainTabs,0,1);
   shell.Controls.Add(MenuLabel("Ctrl + Alt + S   Открыть / скрыть        Ctrl + F   Поиск        Esc   Скрыть",MenuTheme.Muted,9),0,2);
   Controls.Add(shell);Disposed+=(s,e)=>tips.Dispose();
   UpdateConnectionStatus(false);
   ResumeLayout(true);
  }

  string CatalogCaption(){
   try{
    var info=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(root,"catalog-info.json")));
    object build;if(info.TryGetValue("steamBuild",out build)&&build!=null)return "Каталог Steam "+build;
   }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
   return "Локальный каталог";
  }

  void UpdateConnectionStatus(bool fresh){
   status.Text=ready?"●  Игра подключена":fresh?"●  Ожидание персонажа":"○  Нет связи с игрой";
   status.ForeColor=ready?MenuTheme.Positive:fresh?MenuTheme.Warning:MenuTheme.Muted;
   connectionHint.Text=ready?(pending!=""||FeaturePending?"Выполняется запрос…":"Персонаж готов к действиям"):fresh?"Загрузи сохранение":"Запусти игру с UE4SS и загрузи сохранение";
  }

  void BuildCatalogLayout(){
   layout.Dock=DockStyle.Fill;layout.Padding=new Padding(0,9,0,0);layout.Margin=new Padding(0);
   layout.ColumnCount=3;layout.RowCount=1;
   layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,190));
   layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,350));
   layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   layout.Resize+=(s,e)=>{
    float width=layout.ClientSize.Width<1200?308:350;
    if(layout.ColumnStyles[2].Width!=width)layout.ColumnStyles[2].Width=width;
    int rowHeight=layout.ClientSize.Height<560?26:31;
    if(categories.ItemHeight!=rowHeight)categories.ItemHeight=rowHeight;
   };

   BuildCategorySidebar();
   BuildCatalogTable();
   BuildItemCard();
   RefreshCategoryCounts();
  }

  void BuildCategorySidebar(){
   var sidebar=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,BackColor=PanelColor,Padding=new Padding(9,8,9,8),Margin=new Padding(0)};
   sidebar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
   sidebar.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute,62));
   var title=MenuLabel("Категории",MenuTheme.Muted,10,FontStyle.Bold);title.Padding=new Padding(5,0,0,0);
   sidebar.Controls.Add(title,0,0);
   categories.Dock=DockStyle.Fill;categories.Margin=new Padding(0);categories.BackColor=PanelColor;categories.ForeColor=TextColor;
   categories.BorderStyle=BorderStyle.None;categories.DrawMode=DrawMode.OwnerDrawFixed;categories.ItemHeight=31;categories.IntegralHeight=false;categories.AccessibleName="Категории предметов";
   categories.DrawItem+=DrawCategory;
   categories.Items.Add("Все предметы");categories.Items.Add("★ Избранное");
   string[] preferred={"Оружие","Патроны","Обвесы","Броня","Шлемы и маски","Расходники","Артефакты","Детекторы","Квестовые и ключи","Прочее"};
   var ordered=catalog.Select(i=>i.Category).Distinct().OrderBy(c=>{int order=Array.IndexOf(preferred,c);return order<0?Int32.MaxValue:order;}).ThenBy(c=>c,RussianComparer);
   foreach(var category in ordered)categories.Items.Add(category);
   categories.SelectedIndex=0;
   sidebar.Controls.Add(categories,0,1);
   advanced.Text="Квестовые и\nслужебные предметы";advanced.Dock=DockStyle.Fill;advanced.ForeColor=MenuTheme.Warning;advanced.Margin=new Padding(4,4,0,0);
   advanced.AccessibleName="Показать квестовые, чертежи и служебные предметы";
   tips.SetToolTip(advanced,"В расширенном каталоге есть квестовые и служебные ID. Их выдача может зависеть от сюжета и наличия дополнительного контента.");
   sidebar.Controls.Add(advanced,0,2);
   layout.Controls.Add(sidebar,0,0);
  }

  static readonly StringComparer RussianComparer=StringComparer.Create(Russian,true);

  void RefreshCategoryCounts(){
   var available=catalog.Where(i=>advanced.Checked||!i.Restricted).ToList();
   categoryCounts.Clear();
   categoryCounts["Все предметы"]=available.Count;
   categoryCounts["★ Избранное"]=available.Count(i=>favorites.Contains(i.Id));
   foreach(var group in available.GroupBy(i=>i.Category))categoryCounts[group.Key]=group.Count();
   categories.Invalidate();
  }

  void DrawCategory(object sender,DrawItemEventArgs e){
   if(e.Index<0||e.Index>=categories.Items.Count)return;
   string category=(string)categories.Items[e.Index];int count;categoryCounts.TryGetValue(category,out count);
   bool selected=(e.State&DrawItemState.Selected)!=0;
   using(var brush=new SolidBrush(selected?MenuTheme.Selection:PanelColor))e.Graphics.FillRectangle(brush,e.Bounds);
   if(selected)using(var brush=new SolidBrush(Accent))e.Graphics.FillRectangle(brush,e.Bounds.Left,e.Bounds.Top+2,3,e.Bounds.Height-4);
   var textRect=new Rectangle(e.Bounds.Left+9,e.Bounds.Top,e.Bounds.Width-48,e.Bounds.Height);
   string label=category=="Квестовые и ключи"?"Квесты и ключи":category;
   TextRenderer.DrawText(e.Graphics,label,Font,textRect,selected?Accent:count==0?MenuTheme.Muted:TextColor,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
   var countRect=new Rectangle(e.Bounds.Right-40,e.Bounds.Top,32,e.Bounds.Height);
   TextRenderer.DrawText(e.Graphics,count.ToString(Russian),Font,countRect,selected?Accent:MenuTheme.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.Right|TextFormatFlags.SingleLine);
   if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
  }

  void BuildCatalogTable(){
   catalogCenter=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Margin=new Padding(12,0,12,0)};
   catalogCenter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   foreach(var height in new[]{38,40,37,0})catalogCenter.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
   catalogCenter.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   layout.Controls.Add(catalogCenter,1,0);

   var resultHeader=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};
   resultHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,65));resultHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,35));
   categoryTitle.Text="Все предметы";categoryTitle.Dock=DockStyle.Fill;categoryTitle.Margin=new Padding(0);
   categoryTitle.Font=MenuTheme.Heading(19);categoryTitle.ForeColor=TextColor;categoryTitle.AutoEllipsis=true;
   countLabel.Dock=DockStyle.Fill;countLabel.Margin=new Padding(0);countLabel.ForeColor=MenuTheme.Muted;countLabel.TextAlign=ContentAlignment.MiddleRight;countLabel.AutoEllipsis=true;
   resultHeader.Controls.Add(categoryTitle,0,0);resultHeader.Controls.Add(countLabel,1,0);catalogCenter.Controls.Add(resultHeader,0,0);

   var find=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=new Padding(0,2,0,3)};
   find.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,56));find.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));find.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,40));
   find.Controls.Add(MenuLabel("Поиск",MenuTheme.Muted),0,0);
   search.Font=new Font("Segoe UI",12);search.AccessibleName="Поиск предметов по названию, ID или калибру";
   search.BackColor=MenuTheme.Raised;search.ForeColor=TextColor;search.BorderStyle=BorderStyle.FixedSingle;search.Anchor=AnchorStyles.Left|AnchorStyles.Right;search.Margin=new Padding(0,0,5,0);
   tips.SetToolTip(search,"Название, игровой ID, калибр или совместимое оружие");
   find.Controls.Add(search,1,0);
   var clear=Button("×");clear.Dock=DockStyle.Fill;clear.Margin=new Padding(0);clear.Font=new Font("Segoe UI",14);clear.AccessibleName="Очистить поиск";tips.SetToolTip(clear,"Очистить поиск");clear.Click+=(s,e)=>{search.Clear();search.Focus();};find.Controls.Add(clear,2,0);
   catalogCenter.Controls.Add(find,0,1);

   var sortPanel=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=new Padding(0)};
   sortPanel.Controls.Add(Caption("Сортировка"));
   MenuTheme.StyleCombo(sorting);sorting.Width=138;sorting.AccessibleName="Сортировать по";
   sorting.Items.AddRange(Domain.SortFields("Все предметы"));sorting.SelectedIndex=0;sortPanel.Controls.Add(sorting);
   Style(sortDirection);sortDirection.Width=139;sortDirection.Height=28;UpdateSortDirection();sortPanel.Controls.Add(sortDirection);
   showItemIds.Text="ID";showItemIds.AccessibleName="Показывать технические ID и команду";showItemIds.AutoSize=true;showItemIds.Padding=new Padding(4,5,0,0);tips.SetToolTip(showItemIds,"Показать ID в таблице и текст команды в карточке. ID выбранного предмета доступен всегда.");sortPanel.Controls.Add(showItemIds);
   catalogCenter.Controls.Add(sortPanel,0,2);

   artifactContext=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0),AccessibleName="Параметры выбранной категории",Visible=false};
   artifactFilters.Dock=DockStyle.Fill;artifactFilters.WrapContents=false;artifactFilters.Margin=new Padding(0);artifactFilters.Visible=false;artifactFilters.AccessibleName="Фильтры артефактов";
   artifactFilters.Controls.Add(Caption("Редкость"));MenuTheme.StyleCombo(rarity);rarity.Width=175;rarity.AccessibleName="Редкость артефактов";
   rarity.Items.AddRange(new object[]{"Любая редкость","Обычный","Необычный","Редкий","Легендарный"});rarity.SelectedIndex=0;artifactFilters.Controls.Add(rarity);
   artifactContext.Controls.Add(artifactFilters);catalogCenter.Controls.Add(artifactContext,0,3);

   FeatureGrid(grid);grid.AccessibleName="Таблица предметов";
   AddCatalogColumn("fav","★",34,5);AddCatalogColumn("name","Предмет",120,36);AddCatalogColumn("rarity","Редкость",80,17);
   AddCatalogColumn("id","ID",95,30);AddCatalogColumn("weight","Вес, кг",60,10);AddCatalogColumn("cost","Цена",65,13);
   AddCatalogColumn("compatibility","Совместимое оружие",120,36);AddCatalogColumn("caliber","Калибр",78,14);AddCatalogColumn("category","Категория",95,20);
   grid.Columns["fav"].AutoSizeMode=DataGridViewAutoSizeColumnMode.None;grid.Columns["fav"].Width=34;
   grid.Columns["fav"].DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleCenter;grid.Columns["fav"].DefaultCellStyle.ForeColor=Accent;
   foreach(var key in new[]{"weight","cost"})grid.Columns[key].DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
   grid.Columns["cost"].HeaderCell.ToolTipText="Базовая цена до коэффициентов торговца";
   grid.Columns["caliber"].HeaderCell.ToolTipText="Калибр базового прототипа; переоборудование у техника может его изменить";
   grid.Columns["caliber"].DisplayIndex=2;grid.Columns["category"].DisplayIndex=3;
   grid.Columns["rarity"].Visible=false;grid.Columns["compatibility"].Visible=false;grid.Columns["caliber"].Visible=false;grid.Columns["id"].Visible=false;

   catalogCenter.Controls.Add(GridWithEmpty(grid,emptyCatalog),0,4);
  }

  Panel GridWithEmpty(DataGridView view,Label placeholder){
   var host=new Panel{Dock=DockStyle.Fill,BackColor=PanelColor,Margin=new Padding(0,3,0,3)};
   host.Controls.Add(view);
   placeholder.Dock=DockStyle.Fill;placeholder.TextAlign=ContentAlignment.MiddleCenter;placeholder.ForeColor=MenuTheme.Muted;placeholder.BackColor=PanelColor;
   placeholder.Font=new Font("Segoe UI",12);placeholder.Visible=false;host.Controls.Add(placeholder);placeholder.BringToFront();
   return host;
  }

  void AddCatalogColumn(string name,string title,int minimum,float weight){
   var column=new DataGridViewTextBoxColumn{Name=name,HeaderText=title,MinimumWidth=minimum,FillWeight=weight,
    SortMode=name=="fav"||name=="compatibility"?DataGridViewColumnSortMode.NotSortable:DataGridViewColumnSortMode.Programmatic};
   grid.Columns.Add(column);
  }

  void UpdateSortDirection(){
   sortDirection.Text=descending?"↓ По убыванию":"↑ По возрастанию";
   sortDirection.AccessibleName=sortDirection.Text;
  }

  void BuildItemCard(){
   var card=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=PanelColor,ColumnCount=1,RowCount=11,Padding=new Padding(14,10,14,10),Margin=new Padding(0)};
   card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   foreach(int h in new[]{54,27,26,59})card.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
   card.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   foreach(int h in new[]{37,34,46,34})card.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
   commandPreviewRow=new RowStyle(SizeType.Absolute,0);card.RowStyles.Add(commandPreviewRow);
   requestFeedbackRow=new RowStyle(SizeType.Absolute,0);card.RowStyles.Add(requestFeedbackRow);
   layout.Controls.Add(card,2,0);

   var top=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};
   top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,46));
   nameLabel.Dock=DockStyle.Fill;nameLabel.Margin=new Padding(0);nameLabel.ForeColor=TextColor;nameLabel.Font=MenuTheme.Heading(18);nameLabel.AutoEllipsis=true;nameLabel.TextAlign=ContentAlignment.MiddleLeft;nameLabel.AccessibleName="Название выбранного предмета";
   top.Controls.Add(nameLabel,0,0);favorite.Text="☆";favorite.Font=new Font("Segoe UI",20);Style(favorite);favorite.Anchor=AnchorStyles.None;favorite.Size=new Size(40,38);favorite.Margin=new Padding(0);top.Controls.Add(favorite,1,0);
   card.Controls.Add(top,0,0);
   var traits=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};
   traits.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,54));traits.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,46));
   itemMeta.Dock=itemTrait.Dock=DockStyle.Fill;itemMeta.Margin=itemTrait.Margin=new Padding(0);itemMeta.ForeColor=MenuTheme.Muted;
   itemMeta.AutoEllipsis=itemTrait.AutoEllipsis=true;itemMeta.TextAlign=ContentAlignment.MiddleLeft;itemTrait.TextAlign=ContentAlignment.MiddleRight;
   traits.Controls.Add(itemMeta,0,0);traits.Controls.Add(itemTrait,1,0);card.Controls.Add(traits,0,1);

   var identity=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};
   identity.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,28));identity.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   identity.Controls.Add(MenuLabel("ID",MenuTheme.Muted,9),0,0);
   itemId.ReadOnly=true;itemId.BorderStyle=BorderStyle.None;itemId.BackColor=PanelColor;itemId.ForeColor=TextColor;itemId.Font=new Font("Consolas",10);itemId.Dock=DockStyle.Fill;itemId.Margin=new Padding(0,4,0,0);itemId.AccessibleName="ID выбранного предмета";
   identity.Controls.Add(itemId,1,0);card.Controls.Add(identity,0,2);
   var metrics=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=MenuTheme.Raised,ColumnCount=2,RowCount=2,Margin=new Padding(0,3,0,5),Padding=new Padding(10,3,10,3)};
   metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));metrics.RowStyles.Add(new RowStyle(SizeType.Absolute,19));metrics.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   metrics.Controls.Add(MenuLabel("Вес",MenuTheme.Muted,9),0,0);metrics.Controls.Add(MenuLabel("Базовая цена",MenuTheme.Muted,9),1,0);
   foreach(var metric in new[]{itemWeight,itemPrice}){metric.Font=MenuTheme.Heading(14);metric.ForeColor=TextColor;metric.Dock=DockStyle.Fill;metric.Margin=new Padding(0);metric.AutoEllipsis=true;metric.TextAlign=ContentAlignment.MiddleLeft;}
   itemWeight.AccessibleName="Вес предмета";itemPrice.AccessibleName="Базовая цена предмета";
   metrics.Controls.Add(itemWeight,0,1);metrics.Controls.Add(itemPrice,1,1);card.Controls.Add(metrics,0,3);
   tips.SetToolTip(itemPrice,"Базовая цена из прототипа игры до коэффициентов торговца");

   detailTabs.Dock=DockStyle.Fill;detailTabs.Margin=new Padding(0);detailTabs.AccessibleName="Карточка предмета";detailTabs.ItemSize=new Size(110,31);
   propertyTab.BackColor=PanelColor;descriptionTab.BackColor=PanelColor;
   foreach(var box in new[]{artifactProperties,fullDescription}){
    box.ReadOnly=true;box.Dock=DockStyle.Fill;box.BorderStyle=BorderStyle.None;box.BackColor=PanelColor;box.ForeColor=TextColor;
    box.Font=new Font("Segoe UI",10.5f);box.ScrollBars=RichTextBoxScrollBars.Vertical;box.DetectUrls=false;box.WordWrap=true;
   }
   artifactProperties.AccessibleName="Свойства артефакта";fullDescription.AccessibleName="Полное описание предмета";
   propertyTab.Controls.Add(artifactProperties);descriptionTab.Controls.Add(fullDescription);
   compatibility.ReadOnly=true;compatibility.Multiline=true;compatibility.WordWrap=true;compatibility.ScrollBars=ScrollBars.Vertical;compatibility.Dock=DockStyle.Fill;
   compatibility.BorderStyle=BorderStyle.None;compatibility.BackColor=PanelColor;compatibility.ForeColor=TextColor;compatibility.Font=new Font("Segoe UI",10.5f);compatibility.AccessibleName="Совместимость предмета";propertyTab.Controls.Add(compatibility);
   detailTabs.TabPages.Add(descriptionTab);card.Controls.Add(detailTabs,0,4);

   var amount=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0,4,0,0)};
   amount.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));amount.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,94));
   amount.Controls.Add(MenuLabel("Количество",TextColor,10,FontStyle.Bold),0,0);
   FeatureNumber(quantity,1,999,1);quantity.Dock=DockStyle.Fill;quantity.Margin=new Padding(0,3,0,0);quantity.AccessibleName="Количество предметов";amount.Controls.Add(quantity,1,0);card.Controls.Add(amount,0,5);

   var quick=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=new Padding(0)};
   for(int n=0;n<4;n++)quick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
   foreach(int value in new[]{1,10,30,100}){
    int count=value;var button=Button(count.ToString(Russian));button.Dock=DockStyle.Fill;button.Margin=new Padding(0,1,4,2);button.Tag=count;
    button.AccessibleName="Установить количество "+count;tips.SetToolTip(button,"Установить количество "+count);button.Click+=(s,e)=>quantity.Value=count;
    quick.Controls.Add(button,quantityPresets.Count,0);quantityPresets.Add(button);
   }
   card.Controls.Add(quick,0,6);

   spawn.Text="Выдать в инвентарь";MenuTheme.StyleButton(spawn,true);spawn.Dock=DockStyle.Fill;spawn.Margin=new Padding(0,2,0,2);
   spawn.Font=new Font("Segoe UI",11,FontStyle.Bold);spawn.AccessibleName="Выдать в инвентарь";card.Controls.Add(spawn,0,7);
   copyCommand=Button("Копировать команду");copyCommand.Dock=DockStyle.Fill;copyCommand.Margin=new Padding(0,1,0,1);
   copyCommand.Click+=(s,e)=>{
    var item=Selected;if(item==null)return;
    try{Clipboard.SetText(Domain.Command(item.Id,(int)quantity.Value));requestLabel.Text="Команда скопирована";}
    catch(ExternalException){requestLabel.Text="Буфер обмена занят. Попробуй скопировать ещё раз.";}
   };
   card.Controls.Add(copyCommand,0,8);
   preview.ReadOnly=true;preview.Dock=DockStyle.Fill;preview.Margin=new Padding(0,3,0,0);preview.BackColor=PanelColor;preview.ForeColor=MenuTheme.Muted;
   preview.BorderStyle=BorderStyle.None;preview.Font=new Font("Consolas",9);preview.AccessibleName="Команда для выбранного предмета";preview.Visible=false;card.Controls.Add(preview,0,9);
   requestLabel.Dock=DockStyle.Fill;requestLabel.Margin=new Padding(0);requestLabel.ForeColor=Accent;requestLabel.AutoEllipsis=true;
   card.Controls.Add(requestLabel,0,10);
   requestLabel.TextChanged+=(s,e)=>{
    requestFeedbackRow.Height=String.IsNullOrEmpty(requestLabel.Text)?0:38;
    tips.SetToolTip(requestLabel,requestLabel.Text);
   };
   bool compactCard=false;
   card.Resize+=(s,e)=>{
    bool compact=card.ClientSize.Height<570;
    if(compact==compactCard)return;
    compactCard=compact;
    card.SuspendLayout();
    try{
     int[] rows=compact?new[]{44,23,22,49,32,30,40,30}:new[]{54,27,26,59,37,34,46,34};
     for(int index=0;index<4;index++)card.RowStyles[index].Height=rows[index];
     for(int index=4;index<rows.Length;index++)card.RowStyles[index+1].Height=rows[index];
     metrics.RowStyles[0].Height=compact?17:19;
     metrics.Margin=compact?new Padding(0,2,0,3):new Padding(0,3,0,5);
     detailTabs.ItemSize=new Size(110,compact?28:31);
    }finally{card.ResumeLayout(true);}
   };
  }
  void UpdateTechnicalDetails(){
   bool show=showItemIds.Checked;grid.Columns["id"].Visible=show;
   commandPreviewRow.Height=show?26:0;preview.Visible=show;
  }
 }
}
