using System;
using System.Collections.Generic;
using System.Globalization;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading;

namespace ZoneSpawner {
 public sealed class GameLifetime : IDisposable {
  readonly Process owner;readonly Action callback;int fired=0;volatile bool disposed=false;
  public GameLifetime(Process process,Action onExit){
   owner=process;callback=onExit;owner.Exited+=Exited;owner.EnableRaisingEvents=true;
   if(owner.HasExited)NotifyExit();
  }
  void Exited(object sender,EventArgs e){NotifyExit();}
  void NotifyExit(){if(!disposed && Interlocked.Exchange(ref fired,1)==0)callback();}
  public void Dispose(){disposed=true;owner.Exited-=Exited;owner.Dispose();}
 }
 public sealed class ArtifactProperty {
  public string Id {get;set;}public string Name {get;set;}public string Level {get;set;}public string ValueText {get;set;}public string Benefit {get;set;}
  public bool Visible {get;set;}public bool Conditional {get;set;}
 }
 public sealed class Item {
  public string Id {get;set;} public string Name {get;set;} public string English {get;set;}
  public string Category {get;set;} public string Rarity {get;set;} public bool Restricted {get;set;} public string Description {get;set;}
  public double? Weight {get;set;} public double? Cost {get;set;}
  public string Caliber {get;set;} public string CaliberId {get;set;}
  public string[] CompatibleIds {get;set;} public string[] CompatibleNames {get;set;}
  public ArtifactProperty[] ArtifactProperties {get;set;}public string ArtifactNote {get;set;}public bool ArtifactSpecial {get;set;}
 }
 public static class Domain {
  public static string Fold(string s) { return (s??"").ToLowerInvariant().Replace('ё','е'); }
  public static string ItemName(Item item){
   if(item==null)return "";
   if(!String.IsNullOrWhiteSpace(item.Name))return item.Name.Trim();
   if(!String.IsNullOrWhiteSpace(item.English))return item.English.Trim();
   return item.Id??"";
  }
  static string SearchFold(string text){return Fold(text).Replace('×','x').Replace('х','x').Replace(',','.');}
  public static bool Matches(Item i,string query) {
   if(String.IsNullOrWhiteSpace(query))return true;
   string hay=SearchFold(i.Id+" "+ItemName(i)+" "+i.English+" "+i.Category+" "+i.Rarity+" "+i.Caliber+" "+i.CaliberId+" "+String.Join(" ",i.CompatibleIds??new string[0])+" "+String.Join(" ",i.CompatibleNames??new string[0])+" "+String.Join(" ",(i.ArtifactProperties??new ArtifactProperty[0]).Where(p=>p.Visible).Select(p=>p.Name)));
   return SearchFold(query).Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries).All(hay.Contains);
  }
  public static bool RarityMatches(Item i,string rarity) {return rarity=="Любая редкость" || (i.Category=="Артефакты" && i.Rarity==rarity);}
  public static string ArtifactText(Item i){
   if(i==null || i.Category!="Артефакты")return "";
   var lines=new List<string>();if(i.ArtifactSpecial)lines.Add("Особый артефакт — базовые эффекты");
   foreach(var p in (i.ArtifactProperties??new ArtifactProperty[0]).Where(p=>p.Visible))lines.Add((p.Benefit=="Positive"?"+ ":p.Benefit=="Negative"?"− ":"• ")+p.Name+": "+p.ValueText);
   if(!String.IsNullOrEmpty(i.ArtifactNote)){if(lines.Count>0)lines.Add("");lines.Add(i.ArtifactNote);}
   return String.Join("\n",lines);
  }
  public static string[] SortFields(string category) {return category=="Артефакты"?new[]{"Название","Редкость","Категория","ID","Вес","Базовая цена"}:(category=="Оружие"||category=="Патроны")?new[]{"Название","Калибр","Категория","ID","Вес","Базовая цена"}:new[]{"Название","Категория","ID","Вес","Базовая цена"};}
  public static List<Item> FilterCatalog(IEnumerable<Item> source,string category,string query,string rarity,string field,bool descending,bool advanced,HashSet<string> favorites) {
   var items=source.Where(x=>(advanced || !x.Restricted) &&
    (category=="Все предметы" || (category=="★ Избранное"?favorites.Contains(x.Id):x.Category==category)) && Matches(x,query));
   if(category=="Артефакты")items=items.Where(x=>RarityMatches(x,rarity));
   return Sort(items,SortFields(category).Contains(field)?field:"Название",descending);
  }
  public static int RarityRank(string rarity){switch(rarity){case "Обычный":return 1;case "Необычный":return 2;case "Редкий":return 3;case "Легендарный":return 4;default:return 0;}}
  public static List<Item> Sort(IEnumerable<Item> source,string field,bool descending) {
   var names=StringComparer.Create(CultureInfo.GetCultureInfo("ru-RU"),true);
   Func<Item,double?> metric=null;
   if(field=="Редкость")metric=x=>RarityRank(x.Rarity)==0?(double?)null:RarityRank(x.Rarity);
   else if(field=="Вес")metric=x=>x.Weight;
   else if(field=="Базовая цена")metric=x=>x.Cost;
   IOrderedEnumerable<Item> ordered;
   if(metric!=null){var known=source.OrderBy(x=>!metric(x).HasValue);ordered=descending?known.ThenByDescending(metric):known.ThenBy(metric);}
   else {Func<Item,string> key=field=="ID"?(Func<Item,string>)(x=>x.Id):field=="Категория"?(Func<Item,string>)(x=>x.Category):field=="Калибр"?(Func<Item,string>)(x=>x.Caliber):ItemName;var known=source.OrderBy(x=>field=="Калибр"&&String.IsNullOrEmpty(x.Caliber));ordered=descending?known.ThenByDescending(key,names):known.ThenBy(key,names);}
   return ordered.ThenBy(ItemName,names).ThenBy(x=>x.Id,StringComparer.Ordinal).ToList();
  }
  public static string Command(string id,int count) {
   if (!Regex.IsMatch(id??"", @"\A[A-Za-z0-9_]{1,160}\z")) throw new ArgumentException("Неверный ID предмета");
   if (count<1 || count>999) throw new ArgumentOutOfRangeException("count");
   return "XCreateItemInInventoryByID "+id+" 0 "+count+" 1";
  }
  public static long Now() { return (long)(DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds; }
  public static void Atomic(string file,string text) {
   string tmp=file+".tmp"; File.WriteAllText(tmp,text,new UTF8Encoding(false));
   if (File.Exists(file)) File.Replace(tmp,file,null); else File.Move(tmp,file);
  }
  public static void SelfTest(string root) {
   SetupTests.Run(root);
   var all=new JavaScriptSerializer().Deserialize<List<Item>>(File.ReadAllText(Path.Combine(root,"items.json"),Encoding.UTF8));
   if (all.Count<300 || all.Select(x=>x.Id).Distinct().Count()!=all.Count) throw new Exception("Catalog identity");
   var med=all.Single(x=>x.Id=="Medkit");
   if (!Matches(med,"АПТЕЧКА") || !Matches(med,"med kit")) throw new Exception("Search");
   if (Fold("ЁЖ")!="еж" || Matches(med,"неизвестный предмет")) throw new Exception("Normalization");
   if (Command("Medkit",5)!="XCreateItemInInventoryByID Medkit 0 5 1") throw new Exception("Quantity command");
   foreach(var bad in new[]{"Medkit;quit","Medkit\nquit","../Medkit",""}) {
    bool rejected=false;try{Command(bad,1);}catch(ArgumentException){rejected=true;}
    if(!rejected)throw new Exception("Rejected ID "+bad);
   }
   foreach(int count in new[]{0,-1,1000}) {
    bool rejected=false;try{Command("Medkit",count);}catch(ArgumentOutOfRangeException){rejected=true;}
    if(!rejected)throw new Exception("Quantity bounds");
   }
   var compass=all.Single(x=>x.Id=="GArtifactCompass");
   if(compass.ArtifactProperties==null || !compass.ArtifactProperties.Any(p=>p.Id=="ArtifactProtectionStrike4"&&p.Level=="Max"&&p.Benefit=="Positive") || !ArtifactText(compass).Contains("− Радиация: Максимально"))throw new Exception("Artifact property severity or radiation sign");
   if(!Matches(compass,"Броня") || ArtifactText(med)!="")throw new Exception("Artifact property search or category scope");
   var nightstar=all.Single(x=>x.Id=="GArtifactNightStar");if(!ArtifactText(nightstar).Contains("+9 кг") || ArtifactText(nightstar).Contains("Порог замедления"))throw new Exception("Carry weight units or hidden effect display");
   var water=all.Single(x=>x.Id=="AArtifactWeirdWater");if(!water.ArtifactSpecial || !ArtifactText(water).Contains("+50%") || String.IsNullOrEmpty(water.ArtifactNote))throw new Exception("Composite or conditional artifact properties");
   var flower=all.Single(x=>x.Id=="AArtifactWeirdFlower");if(flower.ArtifactProperties.Length!=0 || String.IsNullOrEmpty(flower.ArtifactNote))throw new Exception("Missing special artifact effects must be stated");
   if(compass.Rarity!="Легендарный" || !RarityMatches(compass,"Легендарный") || RarityMatches(med,"Легендарный"))throw new Exception("Rarity filter");
   if(all.Any(x=>x.Id.EndsWith("_Fake")&&!x.Restricted))throw new Exception("Service artifacts visible");
   if(all.Any(x=>x.Category=="Артефакты"&&!x.Restricted&&String.IsNullOrEmpty(x.Rarity)))throw new Exception("Artifact rarity missing");
   var sample=new[]{new Item{Id="unknown",Name="unknown"},new Item{Id="a",Name="a",Rarity="Обычный",Weight=10,Cost=500},new Item{Id="b",Name="b",Rarity="Легендарный",Weight=2,Cost=50}};
   if(Sort(sample,"Редкость",true)[0].Id!="b" || Sort(sample,"Редкость",false)[0].Id!="a" || Sort(sample,"Редкость",true)[2].Id!="unknown")throw new Exception("Rarity ordering");
   if(Sort(sample,"Вес",false)[0].Id!="b" || Sort(sample,"Базовая цена",true)[0].Id!="a")throw new Exception("Numeric ordering");
   var scope=all.Single(x=>x.Id=="RU_X4Scope_1");
   if(scope.CompatibleIds==null || !scope.CompatibleIds.Contains("GunAK74_ST") || !Matches(scope,"GunAK74_ST"))throw new Exception("Compatibility lookup");
   var ak=all.Single(x=>x.Id=="GunAK74_ST");var rat=all.Single(x=>x.Id=="Gun_RatKiller_SMG");var zubr=all.Single(x=>x.Id=="GunZubr_PP");
   if(ak.Caliber!="5.45x39" || rat.Caliber!="9x18" || zubr.Caliber!="9x19" || !Matches(ak,"5.45×39") || !Matches(ak,"5,45х39"))throw new Exception("Weapon caliber or unique variant");
   var missingName=new Item{Id="ServiceItem_1",Name=" ",English=""};
   if(ItemName(missingName)!=missingName.Id || !Matches(missingName,"ServiceItem_1"))throw new Exception("Blank localized name has no usable fallback");
   var ammo=all.Single(x=>x.Id=="A918D");if(!ammo.CompatibleIds.Contains(rat.Id)||ammo.CompatibleIds.Contains(zubr.Id)||!Matches(ammo,"Крысобой"))throw new Exception("Ammo compatibility ignores unique caliber");
   var default308=all.Single(x=>x.Id=="A762NATOD");var ap308=all.Single(x=>x.Id=="A762NATOA");
   if(default308.CompatibleIds.Contains("GunM701_SP")||!ap308.CompatibleIds.Contains("GunM701_SP"))throw new Exception("Ammo type compatibility ignored");
   if(all.Single(x=>x.Id=="AVOG").Category!="Патроны"||!all.Single(x=>x.Id=="AVOG").CompatibleIds.Contains("RU_GLaunch_1")||all.Single(x=>x.Id=="A762D").CompatibleIds.Length!=0)throw new Exception("Launcher ammo or unavailable compatibility");
   var caliberSample=new[]{new Item{Id="a",Name="a",Caliber="9x19"},new Item{Id="b",Name="b",Caliber="5.45x39"},new Item{Id="missing",Name="missing"}};
   if(Sort(caliberSample,"Калибр",false)[0].Id!="b"||Sort(caliberSample,"Калибр",true)[0].Id!="a"||Sort(caliberSample,"Калибр",true)[2].Id!="missing"||SortFields("Артефакты").Contains("Калибр"))throw new Exception("Caliber sorting or scope");
   var weapons=FilterCatalog(all,"Оружие","","Легендарный","Редкость",false,false,new HashSet<string>());
   var normalWeapons=FilterCatalog(all,"Оружие","","Любая редкость","Название",false,false,new HashSet<string>());
   if(weapons.Count==0 || !weapons.Select(x=>x.Id).SequenceEqual(normalWeapons.Select(x=>x.Id)))throw new Exception("Artifact filter/sort leaked into weapons");
   var legendary=FilterCatalog(all,"Артефакты","","Легендарный","Редкость",false,false,new HashSet<string>());
   if(legendary.Count<4 || legendary.Any(x=>x.Rarity!="Легендарный" || x.Restricted))throw new Exception("Artifact filter scope");
   if(SortFields("Все предметы").Contains("Редкость") || !SortFields("Артефакты").Contains("Редкость"))throw new Exception("Sort options scope");
   var starred=FilterCatalog(all,"★ Избранное","","Легендарный","Название",false,false,new HashSet<string>(new[]{"Medkit","GArtifactCompass"}));
   if(starred.Count!=2)throw new Exception("Artifact filter leaked into favorites");
   Console.WriteLine("PASS: catalog, search, quantity, sort order and category scope, compatibility, favorites and service filtering; "+all.Count+" items");
  }
 }
 public sealed partial class SpawnForm:Form {
  static readonly Color Bg=MenuTheme.Background,PanelColor=MenuTheme.Surface,TextColor=MenuTheme.Ink,Accent=MenuTheme.Accent;
  readonly string root,bridge; readonly List<Item> catalog; readonly HashSet<string> favorites=new HashSet<string>();
  readonly TextBox search=new TextBox(),preview=new TextBox(); readonly ListBox categories=new ListBox();
  readonly ComboBox rarity=new ComboBox();
  readonly FlowLayoutPanel artifactFilters=new FlowLayoutPanel();readonly Label categoryTitle=new Label();
  readonly ComboBox sorting=new ComboBox();readonly Button sortDirection=new MenuButton();readonly CheckBox showItemIds=new CheckBox();bool descending=false;
  string categoryKey="Все предметы";readonly Dictionary<string,string> categorySort=new Dictionary<string,string>();readonly Dictionary<string,bool> categoryDescending=new Dictionary<string,bool>();
  readonly TextBox compatibility=new TextBox();
  readonly RichTextBox artifactProperties=new RichTextBox(),fullDescription=new RichTextBox();
  readonly TabControl detailTabs=new MenuTabs();readonly TabPage propertyTab=new TabPage("Свойства"),descriptionTab=new TabPage("Описание");
  readonly TableLayoutPanel layout=new TableLayoutPanel();string detailItemId="";
  readonly NotifyIcon tray=new NotifyIcon();bool exitRequested=false;
  readonly bool testMode;bool suppressInitialShow;
  readonly DataGridView grid=new BufferedGrid(); readonly NumericUpDown quantity=new NumericUpDown();
  readonly Label status=new Label(),countLabel=new Label(),nameLabel=new Label(),requestLabel=new Label();
  readonly Button spawn=new MenuButton(),favorite=new MenuButton(); readonly CheckBox advanced=new CheckBox();
  readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer(); string token="",pending="";long sentAt=0,lastProbe=0; bool ready=false,building=true,hotkey=false,lastKnownReady=false; List<Item> visible=new List<Item>();
  GameLifetime gameLifetime;volatile bool gameEnded=false;
  [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
  [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
  Item Selected {get {return grid.CurrentRow==null?null:grid.CurrentRow.Tag as Item;}}
  public SpawnForm(string folder,bool selfTest=false,bool startHidden=false) {
   testMode=selfTest;suppressInitialShow=startHidden;
   root=folder;bridge=Path.Combine(root,"bridge");Directory.CreateDirectory(bridge);
   catalog=new JavaScriptSerializer().Deserialize<List<Item>>(File.ReadAllText(Path.Combine(root,"items.json"),Encoding.UTF8));
   var favPath=Path.Combine(root,"favorites.txt");if(File.Exists(favPath))foreach(var id in File.ReadAllLines(favPath))favorites.Add(id);
   Text="Zone Spawner — S.T.A.L.K.E.R. 2";BackColor=Bg;ForeColor=TextColor;Font=new Font("Segoe UI",10);
   AutoScaleMode=AutoScaleMode.Dpi;StartPosition=FormStartPosition.CenterScreen;TopMost=true;KeyPreview=true;
   var workArea=Screen.PrimaryScreen.WorkingArea;
   MinimumSize=new Size(Math.Min(1060,workArea.Width),Math.Min(660,workArea.Height));
   ClientSize=new Size(Math.Min(1450,Math.Max(1040,workArea.Width-60)),Math.Min(830,Math.Max(600,workArea.Height-70)));
   BuildCatalogLayout();
   search.TextChanged+=(s,e)=>Filter();categories.SelectedIndexChanged+=(s,e)=>ChangeCategory();
   rarity.SelectedIndexChanged+=(s,e)=>Filter();
   advanced.CheckedChanged+=(s,e)=>{RefreshCategoryCounts();Filter();};
   showItemIds.CheckedChanged+=(s,e)=>UpdateTechnicalDetails();
   grid.SelectionChanged+=(s,e)=>Details();quantity.ValueChanged+=(s,e)=>Details();
   favorite.Click+=(s,e)=>ToggleFavorite();spawn.Click+=(s,e)=>SendRequest();
   grid.CellClick+=(s,e)=>{if(e.RowIndex>=0&&e.ColumnIndex==0){grid.CurrentCell=grid.Rows[e.RowIndex].Cells[1];ToggleFavorite();}};
   sorting.SelectedIndexChanged+=(s,e)=>Filter();sortDirection.Click+=(s,e)=>{descending=!descending;UpdateSortDirection();Filter();};
   grid.ColumnHeaderMouseClick+=(s,e)=>{
    if(e.ColumnIndex<1||e.ColumnIndex>=CatalogSortFields.Length)return;
    string field=CatalogSortFields[e.ColumnIndex];if(!Domain.SortFields(categoryKey).Contains(field))return;
    if(sorting.SelectedItem as string==field){descending=!descending;UpdateSortDirection();Filter();}else sorting.SelectedItem=field;
   };
   InitializeFeatures();
   KeyDown+=(s,e)=>{if(e.Control&&e.KeyCode==Keys.F){FocusActiveSearch();e.SuppressKeyPress=true;}else if(e.KeyCode==Keys.Escape){Hide();e.SuppressKeyPress=true;}};
   timer.Interval=500;timer.Tick+=(s,e)=>Pulse();if(!selfTest)timer.Start();rarity.Enabled=false;building=false;Filter();Pulse();
   Shown+=(s,e)=>{if(mainTabs.SelectedTab==teleportPage)ApplyTeleportTarget();Probe(true);Pulse();if(!hotkey && !testMode)requestLabel.Text="Ctrl+Alt+S занят другим приложением. Окно доступно через панель задач.";};
   tray.Icon=SystemIcons.Application;tray.Text="Zone Spawner — Ctrl + Alt + S";tray.Visible=!selfTest;var trayMenu=new ContextMenuStrip();trayMenu.Items.Add("Открыть меню",null,(s,e)=>OpenMenu());trayMenu.Items.Add("Завершить",null,(s,e)=>{exitRequested=true;Close();});tray.ContextMenuStrip=trayMenu;tray.DoubleClick+=(s,e)=>OpenMenu();
   FormClosing+=(s,e)=>{if(!exitRequested && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
   FormClosed+=(s,e)=>{timer.Stop();tray.Visible=false;tray.Dispose();if(gameLifetime!=null)gameLifetime.Dispose();};
  }
  static Button Button(string text){var button=new MenuButton{Text=text};Style(button);return button;}
  static void Style(Button button){MenuTheme.StyleButton(button);}
  void ChangeCategory(){
   if(building)return;
   categorySort[categoryKey]=sorting.SelectedItem as string;categoryDescending[categoryKey]=descending;
   building=true;
   try{
    categoryKey=categories.SelectedItem as string??"Все предметы";categoryTitle.Text=categoryKey;
    bool artifacts=categoryKey=="Артефакты";
    artifactContext.Visible=artifactFilters.Visible=rarity.Enabled=artifacts;
    catalogCenter.RowStyles[3].Height=artifacts?37:0;
    sorting.Items.Clear();sorting.Items.AddRange(Domain.SortFields(categoryKey));
    string saved;sorting.SelectedItem=categorySort.TryGetValue(categoryKey,out saved)&&sorting.Items.Contains(saved)?saved:"Название";
    bool savedDirection;descending=categoryDescending.TryGetValue(categoryKey,out savedDirection)&&savedDirection;UpdateSortDirection();
    grid.Columns["rarity"].Visible=artifacts;
    grid.Columns["compatibility"].Visible=categoryKey=="Обвесы"||categoryKey=="Патроны";
    grid.Columns["caliber"].Visible=categoryKey=="Оружие"||categoryKey=="Патроны";
    grid.Columns["category"].Visible=categoryKey=="Все предметы"||categoryKey=="★ Избранное";
   }finally{building=false;}
   Filter();
  }
  void Filter() {
   if(building)return;
   string selectedId=Selected==null?null:Selected.Id;
   visible=Domain.FilterCatalog(catalog,categoryKey,search.Text,rarity.SelectedItem as string,sorting.SelectedItem as string,descending,advanced.Checked,favorites);
   building=true;grid.SuspendLayout();
   try{
    grid.Rows.Clear();
    foreach(var item in visible){
     string compatible=String.Join(", ",item.CompatibleNames??new string[0]);
     if((item.Category=="Патроны"||item.Category=="Обвесы")&&compatible=="")compatible="Не указано";
     int index=grid.Rows.Add(favorites.Contains(item.Id)?"★":"",Domain.ItemName(item),item.Rarity,item.Id,
      item.Weight.HasValue?item.Weight.Value.ToString("0.###",Russian):"—",item.Cost.HasValue?item.Cost.Value.ToString("N0",Russian):"—",
      compatible,String.IsNullOrEmpty(item.Caliber)?"—":item.Caliber,item.Category);
     var row=grid.Rows[index];row.Tag=item;
     row.Cells[0].ToolTipText=favorites.Contains(item.Id)?"Убрать из избранного":"Добавить в избранное";
     row.Cells[1].ToolTipText=Domain.ItemName(item)+" · "+item.Id;
     row.Cells[2].Style.ForeColor=row.Cells[2].Style.SelectionForeColor=RarityColor(item.Rarity);
     row.Cells[3].ToolTipText=item.Id;row.Cells[6].ToolTipText=CompatibilityText(item);
     row.Cells[7].ToolTipText=String.IsNullOrEmpty(item.Caliber)?"Калибр не указан для этого предмета.":"Базовый калибр "+item.Caliber+". Переоборудование у техника может его изменить.";
    }
    for(int n=1;n<CatalogSortFields.Length;n++)grid.Columns[n].HeaderCell.SortGlyphDirection=CatalogSortFields[n]==sorting.SelectedItem as string?(descending?SortOrder.Descending:SortOrder.Ascending):SortOrder.None;
    if(grid.Rows.Count>0){var row=grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(x=>((Item)x.Tag).Id==selectedId)??grid.Rows[0];grid.CurrentCell=row.Cells[1];}
   }finally{grid.ResumeLayout();building=false;}
   int available;categoryCounts.TryGetValue(categoryKey,out available);
   countLabel.Text=visible.Count==available?"Всего "+available:visible.Count+" из "+available;
   tips.SetToolTip(countLabel,categoryKey=="Все предметы"?"Всего в каталоге "+catalog.Count+" предметов. Квестовые и служебные можно включить слева.":"");
   emptyCatalog.Text=!advanced.Checked&&available==0&&categoryKey!="★ Избранное"?"В этой категории нет обычных предметов.\nКвестовые и служебные можно включить слева.":categoryKey=="★ Избранное"&&available==0?"Избранное пока пусто.\nОтметь нужные предметы звёздочкой.":"Ничего не найдено.\nПопробуй другой запрос или очисти фильтр.";
   emptyCatalog.Visible=visible.Count==0;if(emptyCatalog.Visible)emptyCatalog.BringToFront();
   Details();
  }
  static Color RarityColor(string rarity){switch(rarity){case "Необычный":return MenuTheme.Positive;case "Редкий":return Color.FromArgb(157,198,240);case "Легендарный":return MenuTheme.Accent;default:return TextColor;}}
  static string CompatibilityText(Item item){
   if(item==null)return "";
   if(item.CompatibleIds==null||item.CompatibleIds.Length==0)return item.Category=="Обвесы"||item.Category=="Патроны"?"Совместимость не указана в конфигурации игры.":"";
   string title=item.Category=="Патроны"?"Калибр "+item.Caliber+"\r\nСовместимое оружие и гранатомёты\r\n\r\n":"Совместимое оружие\r\n\r\n";
   var names=item.CompatibleIds.Select((id,n)=>{
    string name=item.CompatibleNames!=null&&n<item.CompatibleNames.Length?item.CompatibleNames[n]:null;
    return String.IsNullOrWhiteSpace(name)||name==id?id:name+" ["+id+"]";
   });
   string note=item.Category=="Обвесы"?"Для установки может требоваться крепление или улучшение у техника.":"Базовая конфигурация. После смены калибра у техника совместимость может измениться.";
   note+=" Наличие отдельных моделей зависит от дополнительного контента.";
   return title+String.Join("\r\n",names)+"\r\n\r\n"+note;
  }
  string WeaponCompatibilityText(Item weapon){
   var compatible=catalog.Where(i=>!i.Restricted&&(i.CompatibleIds??new string[0]).Contains(weapon.Id)).ToList();
   var sections=new List<string>();
   foreach(var category in new[]{"Патроны","Обвесы"}){
    var names=Domain.Sort(compatible.Where(i=>i.Category==category),"Название",false).Select(i=>Domain.ItemName(i)+" ["+i.Id+"]");
    string list=String.Join("\r\n",names);sections.Add(category+"\r\n"+(list==""?"Нет подтверждённых позиций в каталоге.":list));
   }
   return String.Join("\r\n\r\n",sections)+"\r\n\r\nСовместимость относится к базовой модели. Дополнительный контент и переоборудование у техника могут влиять на доступность.";
  }
  void Details() {
   if(building)return;
   var i=Selected;nameLabel.Text=i==null?"Ничего не найдено":Domain.ItemName(i);
   string nextId=i==null?"":i.Id;
   if(detailItemId!=nextId || detailTabs.TabPages.Count==0){
    detailItemId=nextId;bool artifact=i!=null&&i.Category=="Артефакты",weapon=i!=null&&i.Category=="Оружие",fitting=i!=null&&(weapon||i.Category=="Обвесы"||i.Category=="Патроны");
    detailTabs.TabPages.Clear();artifactProperties.Visible=artifact;compatibility.Visible=fitting;
    if(artifact || fitting){propertyTab.Text=artifact?"Свойства":weapon?"Снаряжение":"Совместимость";detailTabs.TabPages.Add(propertyTab);}
    detailTabs.TabPages.Add(descriptionTab);detailTabs.SelectedIndex=0;
    itemId.Text=i==null?"":i.Id;
    itemMeta.Text=i==null?"":i.Restricted?"Служебный предмет":i.Category;
    itemMeta.ForeColor=i!=null&&i.Restricted?MenuTheme.Warning:MenuTheme.Muted;
    itemTrait.Text=i==null?"":artifact?(i.Rarity??""):String.IsNullOrEmpty(i.Caliber)?"":"Калибр "+i.Caliber;
    itemTrait.ForeColor=artifact?RarityColor(i.Rarity):TextColor;
    itemWeight.Text=i!=null&&i.Weight.HasValue?i.Weight.Value.ToString("0.###",Russian)+" кг":"—";
    itemPrice.Text=i!=null&&i.Cost.HasValue?i.Cost.Value.ToString("N0",Russian):"—";
    tips.SetToolTip(nameLabel,i==null?"":Domain.ItemName(i));
    fullDescription.Text=i==null?"Попробуй другое название или ID.":(i.Restricted?"Квестовый / служебный предмет.\n\n":"")+(String.IsNullOrWhiteSpace(i.Description)?"Описание отсутствует в локальном каталоге.":i.Description);
    compatibility.Text=weapon?WeaponCompatibilityText(i):CompatibilityText(i);
    artifactProperties.Text=Domain.ArtifactText(i).Replace("\n+ ","\n\n+ ").Replace("\n− ","\n\n− ").Replace("\n• ","\n\n• ");
    int offset=0;
    foreach(string rawLine in artifactProperties.Text.Split('\n')){
     string line=rawLine.TrimEnd('\r');
     if(line.Length>0){
      artifactProperties.Select(offset,line.Length);
      artifactProperties.SelectionColor=line.StartsWith("+ ")?MenuTheme.Positive:line.StartsWith("− ")?MenuTheme.Warning:TextColor;
     }
     offset+=rawLine.Length+1;
    }
    artifactProperties.Select(0,0);artifactProperties.ScrollToCaret();
   }
   string command=i==null?"":Domain.Command(i.Id,(int)quantity.Value);if(preview.Text!=command)preview.Text=command;
   bool selected=i!=null,starred=selected&&favorites.Contains(i.Id);
   favorite.Enabled=copyCommand.Enabled=quantity.Enabled=selected;
   foreach(var preset in quantityPresets){
    bool current=selected&&(int)preset.Tag==(int)quantity.Value;preset.Enabled=selected;
    preset.BackColor=current?MenuTheme.Selection:MenuTheme.Raised;preset.ForeColor=current?Accent:TextColor;
    preset.FlatAppearance.BorderColor=current?Accent:MenuTheme.Border;
   }
   string favoriteAction=starred?"Убрать из избранного":"Добавить в избранное";
   if(favorite.AccessibleName!=favoriteAction){favorite.AccessibleName=favoriteAction;tips.SetToolTip(favorite,favoriteAction);}
   favorite.Text=starred?"★":"☆";favorite.ForeColor=starred?Accent:TextColor;UpdateSpawnAction();
  }
  void UpdateSpawnAction(){spawn.Enabled=Selected!=null&&ready&&pending==""&&!FeaturePending;}
  void ToggleFavorite() {var i=Selected;if(i==null)return;bool adding=!favorites.Contains(i.Id);if(adding)favorites.Add(i.Id);else favorites.Remove(i.Id);try{Domain.Atomic(Path.Combine(root,"favorites.txt"),String.Join("\n",favorites.OrderBy(x=>x))+"\n");RefreshCategoryCounts();Filter();}catch(IOException){if(adding)favorites.Remove(i.Id);else favorites.Add(i.Id);requestLabel.Text="Не удалось сохранить избранное. Проверь доступ к папке меню.";}catch(UnauthorizedAccessException){if(adding)favorites.Remove(i.Id);else favorites.Add(i.Id);requestLabel.Text="Нет доступа к файлу избранного.";}}
  void Pulse() {
   if((!Visible || WindowState==FormWindowState.Minimized) && pending=="" && !FeaturePending)return;
   Probe(false);
   ready=false;bool fresh=false;string previousToken=token;
   try {var file=Path.Combine(bridge,"status.txt");if(File.Exists(file)) {var parts=File.ReadAllText(file).Trim().Split('\t');long stamp;
    if(parts.Length>=3&&Regex.IsMatch(parts[0],@"\A[A-Za-z0-9_-]+\z")&&(parts[1]=="ready"||parts[1]=="waiting")&&long.TryParse(parts[2],out stamp)&&Domain.Now()-stamp<=4&&stamp<=Domain.Now()+2){token=parts[0];fresh=true;ready=parts[1]=="ready";}
   }}catch(IOException){}catch(UnauthorizedAccessException){}
   if(fresh){
    if(previousToken!=token||lastKnownReady&&!ready)InvalidateFeatureSession();
    lastKnownReady=ready;
   }
   if(pending!="") {
    try {string ack=Path.Combine(bridge,"response.txt");if(File.Exists(ack)){var p=File.ReadAllText(ack).Trim().Split('\t');if(p.Length>=2&&p[0]==pending){requestLabel.Text=p[1]=="submitted"?"Команда выдана игре. Проверь предмет в инвентаре.":"Выдача отклонена: "+(p.Length>2?p[2]:p[1]);pending="";FeatureSpawnCompleted(p[1]=="submitted",requestLabel.Text);}}}catch(IOException){}
    if(pending!=""&&Domain.Now()-sentAt>15){requestLabel.Text="Нет ответа от игры. Запрос истёк; автоматического повтора нет.";pending="";FeatureSpawnCompleted(false,requestLabel.Text);}
   }
   FeaturePulse();UpdateSpawnAction();UpdateConnectionStatus(fresh);
  }
  void SendRequest() {
   SendItem(Selected,(int)quantity.Value,false);
  }
  void Probe(bool force){
   if(!Visible || WindowState==FormWindowState.Minimized)return;
   long now=Domain.Now();if(!force && now-lastProbe<2)return;
   try{Domain.Atomic(Path.Combine(bridge,"probe.txt"),Guid.NewGuid().ToString("N")+"\t"+now+"\n");lastProbe=now;}
   catch(IOException){requestLabel.Text="Не удалось проверить связь с игрой.";}
   catch(UnauthorizedAccessException){requestLabel.Text="Нет доступа к папке связи с игрой.";}
  }
  void FocusActiveSearch(){var input=FeatureSearch();if(input!=null&&input.Visible&&input.Focus())input.SelectAll();}
  void OpenMenu(){Show();if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;Activate();FocusActiveSearch();Probe(true);Pulse();}
  public void BindGame(Process process){gameLifetime=new GameLifetime(process,GameExited);}
  void GameExited(){
   gameEnded=true;
   try{if(IsHandleCreated && !IsDisposed)BeginInvoke((Action)ExitWithGame);}catch(InvalidOperationException){}
  }
  void ExitWithGame(){if(IsDisposed)return;exitRequested=true;Close();}
  protected override void SetVisibleCore(bool value){
   if(value && suppressInitialShow){suppressInitialShow=false;value=false;if(!IsHandleCreated)CreateHandle();}
   base.SetVisibleCore(value);
  }
  protected override void OnHandleCreated(EventArgs e){
   base.OnHandleCreated(e);
   if(!testMode)hotkey=RegisterHotKey(Handle,1,0x4003,(uint)Keys.S);
   if(gameEnded)BeginInvoke((Action)ExitWithGame);
  }
  protected override void OnHandleDestroyed(EventArgs e){
   if(hotkey){UnregisterHotKey(Handle,1);hotkey=false;}
   base.OnHandleDestroyed(e);
  }
  protected override void WndProc(ref Message m){if(m.Msg==0x0312&&m.WParam.ToInt32()==1){if(Visible && WindowState!=FormWindowState.Minimized)Hide();else OpenMenu();}base.WndProc(ref m);}
  public static void ReviewSelfTest(string root){
   DoorCodesSelfTest(root);
   LocationData.SelfTest(root);
   LocationViewSelfTest(root);
   FeatureData.SelfTest(root);
   FeatureViewSelfTest(root);
   using(var form=new SpawnForm(root,true)){
    form.Pulse();if(form.lastProbe!=0)throw new Exception("Hidden menu sends readiness probes");
    if(form.rarity.Parent!=form.artifactFilters || form.artifactFilters.Parent.AccessibleName!="Параметры выбранной категории")throw new Exception("Rarity filter outside category panel");
    form.categories.SelectedItem="Артефакты";form.rarity.SelectedItem="Легендарный";form.sorting.SelectedItem="Редкость";form.descending=true;form.Filter();
    if(!form.grid.Columns[2].Visible || form.visible.Count<4 || form.visible.Any(x=>x.Rarity!="Легендарный"))throw new Exception("Artifact view");
    form.categories.SelectedItem="Оружие";
    if(form.rarity.Enabled || form.grid.Columns[2].Visible || form.sorting.Items.Contains("Редкость") || form.sorting.SelectedItem as string!="Название" || form.descending || form.visible.Any(x=>x.Category!="Оружие") || form.visible.Count==0)throw new Exception("Weapon view inherits artifact filters");
    form.sorting.SelectedItem="Вес";form.categories.SelectedItem="Артефакты";
    if(form.sorting.SelectedItem as string!="Редкость" || !form.descending || form.rarity.SelectedItem as string!="Легендарный" || form.visible.Any(i=>i.Rarity!="Легендарный"))throw new Exception("Artifact sort/filter restoration");
    form.categories.SelectedItem="Оружие";
    if(form.sorting.SelectedItem as string!="Вес" || form.descending)throw new Exception("Weapon sort restoration");
    if(!form.grid.Columns[7].Visible||form.grid.Columns[6].Visible||!form.sorting.Items.Contains("Калибр"))throw new Exception("Weapon caliber column scope");
    form.search.Text="Gun_RatKiller_SMG";if(form.grid.Rows.Count!=1||form.grid.Rows[0].Cells[7].Value as string!="9x18")throw new Exception("Weapon caliber cell");
    form.search.Clear();form.sorting.SelectedItem="Калибр";form.categories.SelectedItem="Патроны";form.search.Text="Крысобой";
    if(!form.grid.Columns[6].Visible||!form.grid.Columns[7].Visible||form.visible.Count==0||form.visible.Any(x=>!x.CompatibleIds.Contains("Gun_RatKiller_SMG"))||form.detailTabs.TabPages[0].Text!="Совместимость"||!form.compatibility.Text.Contains("9x18"))throw new Exception("Ammo compatibility column, search or card");
    form.search.Clear();form.search.Text="A762D";if(form.visible.Count!=1||!form.compatibility.Text.Contains("не указана"))throw new Exception("Unknown ammo compatibility not explained");
    form.search.Clear();form.categories.SelectedItem="Оружие";if(form.sorting.SelectedItem as string!="Калибр")throw new Exception("Caliber sorting restoration");
    form.categories.SelectedItem="Артефакты";if(form.grid.Columns[6].Visible||form.grid.Columns[7].Visible||form.sorting.Items.Contains("Калибр"))throw new Exception("Caliber leaked into artifacts");
    form.categories.SelectedItem="Обвесы";form.search.Text="GunAK74_ST";
    if(!form.grid.Columns[6].Visible || form.visible.Count==0 || form.visible.Any(x=>x.CompatibleIds==null || !x.CompatibleIds.Contains("GunAK74_ST")))throw new Exception("Attachment compatibility search");
    form.quantity.Value=5;form.Details();if(!form.preview.Text.EndsWith(" 0 5 1"))throw new Exception("Quantity preview");
    form.search.Text="__there_is_no_such_item__";if(form.visible.Count!=0 || form.spawn.Enabled)throw new Exception("Empty search state");
    if(form.quantity.Minimum!=1 || form.quantity.Maximum!=999)throw new Exception("Quantity controls");
    form.search.Clear();form.categories.SelectedItem="Артефакты";form.rarity.SelectedItem="Любая редкость";form.search.Text="GArtifactCompass";form.Details();
    if(form.detailTabs.TabPages.Count!=2 || form.detailTabs.TabPages[0].Text!="Свойства" || !form.artifactProperties.Text.Contains("− Радиация: Максимально"))throw new Exception("Artifact property card");
    int radiation=form.artifactProperties.Text.IndexOf("− Радиация");form.artifactProperties.Select(radiation,1);
    if(form.artifactProperties.SelectionColor!=MenuTheme.Warning)throw new Exception("Harmful artifact effect is not marked");
    form.detailTabs.SelectedTab=form.descriptionTab;form.pending="tab_retention_check";form.sentAt=Domain.Now();form.Pulse();form.pending="";
    if(form.detailTabs.SelectedTab!=form.descriptionTab || form.fullDescription.Text.Replace("\r\n","\n")!=form.Selected.Description.Replace("\r\n","\n"))throw new Exception("Full description or selected tab changes during status refresh");
    form.search.Text="AArtifactWeirdFlower";form.Details();if(!form.artifactProperties.Text.Contains("Фиксированные эффекты") || form.fullDescription.Text.Replace("\r\n","\n")!=form.Selected.Description.Replace("\r\n","\n"))throw new Exception("Special artifact missing data or full description");
    form.search.Clear();form.categories.SelectedItem="Обвесы";form.search.Text="RU_X4Scope_1";
    if(form.detailTabs.TabPages[0].Text!="Совместимость" || !form.compatibility.Text.Contains("GunAK74_ST"))throw new Exception("Attachment card lost compatibility");
    form.search.Clear();form.categories.SelectedItem="Оружие";form.search.Text="Gun_RatKiller_SMG";
    if(form.detailTabs.TabPages.Count!=2 || form.detailTabs.TabPages[0].Text!="Снаряжение" || form.artifactProperties.Text!=""||!form.compatibility.Text.Contains("A918D")||form.compatibility.Text.Contains("A919D"))throw new Exception("Weapon equipment card or artifact scope");
    form.advanced.Checked=true;form.categories.SelectedItem="Квестовые и ключи";form.search.Text="QuestItemTemplate";
    if(form.grid.Rows.Count!=1||String.IsNullOrWhiteSpace((string)form.grid.Rows[0].Cells[1].Value)||form.itemId.Text!="QuestItemTemplate")throw new Exception("Service item without localized name is unreadable");
    form.timer.Dispose();form.tray.Dispose();
   }
   Console.WriteLine("PASS: category placement, artifact-only controls, independent sorting, weapon calibers, ammunition compatibility, quantity and empty results in the WinForms view");
   Console.WriteLine("PASS: artifact effects, harmful-effect color, full description, tab retention, missing special effects and attachment card");
   using(var form=new SpawnForm(root,true,true)){
    form.Show();form.Pulse();
    if(form.Visible || !form.IsHandleCreated || form.suppressInitialShow || form.lastProbe!=0)throw new Exception("Hidden startup does not initialize a window handle or sends a probe");
    form.timer.Dispose();form.tray.Dispose();
   }
   Console.WriteLine("PASS: hidden startup creates a message handle without showing the menu or polling the game");
  }
  public static void StartupSelfTest(string root){
   using(var form=new SpawnForm(root,false,true)){
    form.Show();
    try{
     if(form.Visible || !form.IsHandleCreated || !form.hotkey || form.lastProbe!=0)throw new Exception("Hidden startup or native Ctrl+Alt+S registration failed");
     Console.WriteLine("PASS: hidden menu successfully registered native Ctrl+Alt+S");
    }finally{form.timer.Stop();form.timer.Dispose();form.tray.Visible=false;form.tray.Dispose();}
   }
  }
  public static void LifetimeSelfTest(string root,Process process){
   using(var form=new SpawnForm(root,true,true))using(var deadline=new System.Windows.Forms.Timer()){
    bool timedOut=false;deadline.Interval=5000;deadline.Tick+=(s,e)=>{timedOut=true;form.ExitWithGame();};
    form.BindGame(process);deadline.Start();Application.Run(form);deadline.Stop();
    if(timedOut || !form.gameEnded || !form.exitRequested || form.lastProbe!=0)throw new Exception("Menu failed to exit with its owner or polled the game");
   }
   Console.WriteLine("PASS: hidden menu exits with its owner process without polling");
  }
 }
 public static class Program {
  sealed class Installation {public string GameRoot {get;set;}}
  static Process OpenGame(string root,int pid){
   var installation=new JavaScriptSerializer().Deserialize<Installation>(File.ReadAllText(Path.Combine(root,"installed-manifest.json")));
   string expected=Path.GetFullPath(Path.Combine(installation.GameRoot,@"Stalker2\Binaries\Win64\Stalker2-Win64-Shipping.exe"));
   Process process=Process.GetProcessById(pid);
   try{if(process.HasExited || !String.Equals(process.MainModule.FileName,expected,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Game process does not match the installed game");return process;}
   catch{process.Dispose();throw;}
  }
  [STAThread] public static int Main(string[] args) {
   string root=AppDomain.CurrentDomain.BaseDirectory;
   if(args.Contains("--self-test")){Domain.SelfTest(root);return 0;}
   bool created;using(var mutex=new System.Threading.Mutex(true,"Local\\ZoneSpawnerMenu",out created)){
    if(!created){if(!args.Contains("--start-hidden"))MessageBox.Show("Zone Spawner уже запущен. Нажми Ctrl+Alt+S.");return 0;}
    try{
     Process game=null;int index=Array.IndexOf(args,"--game-pid");
     if(index>=0){int pid;if(index+1>=args.Length || !Int32.TryParse(args[index+1],out pid) || pid<=0)throw new ArgumentException("Invalid game PID");game=OpenGame(root,pid);}
     Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
     using(var form=new SpawnForm(root,false,args.Contains("--start-hidden"))){if(game!=null)form.BindGame(game);Application.Run(form);}return 0;
    }
    catch(Exception e){if(args.Contains("--start-hidden")){try{Domain.Atomic(Path.Combine(root,"bridge","menu-error.txt"),e.Message+"\n");}catch{} }else MessageBox.Show(e.Message,"Zone Spawner");return 1;}
   }
  }
 }
}
