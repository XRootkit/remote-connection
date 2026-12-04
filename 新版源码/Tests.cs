using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RemoteDesktopList {
    internal static class Tests {
        static void Require(bool ok,string reason){if(!ok)throw new Exception(reason);}
        static T Private<T>(object target,string member){return (T)target.GetType().GetField(member,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(target);}
        static object Call(object target,string member,params object[] args){return target.GetType().GetMethod(member,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(target,args);}
        static Control Named(Control root,string label){
            if(root.AccessibleName==label)return root;
            foreach(Control child in root.Controls){var found=Named(child,label);if(found!=null)return found;}return null;
        }
        static void Capture(Form form,string file){
            if(!form.Visible){form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-4000,-4000);form.ShowInTaskbar=false;form.Show();Application.DoEvents();
}
            using(var bmp=new System.Drawing.Bitmap(form.Width,form.Height)){form.DrawToBitmap(bmp,new System.Drawing.Rectangle(0,0,bmp.Width,bmp.Height));bmp.Save(file,System.Drawing.Imaging.ImageFormat.Png);}
        }
        static bool PressEditorKey(TextBox editor,Keys key){
            var msg=Message.Create(editor.Handle,0x0100,new IntPtr((int)key),IntPtr.Zero);
            return (bool)editor.GetType().GetMethod("ProcessCmdKey",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(editor,new object[]{msg,key});
        }
        static int LeftIn(Form form,Control control){return form.PointToClient(control.PointToScreen(System.Drawing.Point.Empty)).X;}
        [STAThread] static int Main(string[] argv){
            string stem=Path.Combine(Path.GetTempPath(),"RemoteDesktopList-fixture-"+Guid.NewGuid().ToString("N"));
            string json=stem+".json",csv=stem+".csv",rdp=stem+".rdp";
            try {
                if(argv.Length==0){
                    var demo=new StringBuilder();
                    for(int i=1;i<=7;i++)demo.Append("192.0.2.").Append(i+20).Append(i==1?"||":"|3389|").Append("fixture-user|FIXTURE_ONLY|\r\n");
                    demo.Append("#admin:1\r\n");
                    var legacyTransform=typeof(Config).GetMethod("LegacyTransform",BindingFlags.NonPublic|BindingFlags.Static);
                    var fixture=stem+"-release-fixture.ini";
                    File.WriteAllBytes(fixture,(byte[])legacyTransform.Invoke(null,new object[]{Encoding.GetEncoding(936).GetBytes(demo.ToString())}));
                    argv=new[]{fixture};
                }
                var raw=File.ReadAllBytes(argv[0]);var legacy=Config.ReadLegacy(argv[0]);
                Require(legacy.Entries.Count==7 && legacy.DefaultPorts==1 && legacy.Skipped==0,"Unexpected legacy count");
                Require(legacy.Entries.All(e=>e.Notes=="")&&legacy.AdminSession,"Unexpected fixture notes/flags");
                Require(raw.SequenceEqual(File.ReadAllBytes(argv[0])),"Original file changed");
                Console.WriteLine("Legacy INI: 7 entries, 1 default port, unchanged");
                var transform=typeof(Config).GetMethod("LegacyTransform",BindingFlags.NonPublic|BindingFlags.Static);
                var synthetic=(byte[])transform.Invoke(null,new object[]{Encoding.GetEncoding(936).GetBytes("example.test||管理账号|NEVER_COPY_THIS|机房备注\r\n#admin:1\r\n#Start:1\r\n#LoadinPass:<ALSO_NOT_IMPORTED>\r\n")});
                var migrated=Config.ParseLegacy(synthetic).Entries.Single();Require(migrated.User=="管理账号"&&migrated.Port==3389&&migrated.Notes=="机房备注","Chinese fields/default port");
                bool admin;File.WriteAllBytes(stem+".ini",synthetic);Require(Config.ReadLegacyPassword(stem+".ini",0,migrated,out admin)=="NEVER_COPY_THIS"&&admin,"Legacy credential lookup failed");
                var x=Config.Normalize(new Entry { Host="192.0.2.21",Port=3391,User="test-user",Name="@主机, \"一\"",Group="测试",Notes="=literal",List="例子"},"默认列表");
                var state=Config.New();state.Dark=true;state.LastList=x.List;state.Servers.Add(x);state.Servers.Add(migrated);Config.Save(json,state);Config.Save(json,state);
                var loaded=Config.Load(json);Require(loaded.Dark && loaded.Servers.Count==2 && loaded.Servers[0].Address=="192.0.2.21:3391" && loaded.Servers[0].Notes=="=literal","JSON roundtrip");
                Require(!File.ReadAllText(json).Contains("NEVER_COPY_THIS")&&!File.ReadAllText(json).Contains("ALSO_NOT_IMPORTED"),"Private fields persisted");
                Config.ExportCsv(csv,state.Servers);var table=Config.ReadCsv(csv);Require(table.Entries[0].Name==x.Name&&table.Entries[0].Notes=="=literal"&&table.Entries[1].User==migrated.User,"CSV roundtrip");
                Config.WriteRdp(rdp,x);var pc=File.ReadAllText(rdp);Require(pc.Contains("full address:s:192.0.2.21:3391")&&pc.Contains("username:s:test-user")&&!pc.Contains("password 51"),"RDP writer");
                bool rejected=false;try {Config.Normalize(new Entry{Host="example.test\npassword",Port=3389},"test");}catch(InvalidDataException){rejected=true;}Require(rejected,"Malformed host accepted");
                Console.WriteLine("JSON and CSV round-trip, RDP export, validation and credential exclusions: passed");
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                var badgeCircle=new System.Drawing.Rectangle(16,9,17,22);
                foreach(string digits in new[]{"1","8","10","19","100","1000","10000"})
                    using(var glyph=MainWindow.BadgeGlyph(digits,System.Drawing.SystemFonts.DefaultFont.FontFamily,badgeCircle)){
                        var ink=glyph.GetBounds();
                        Require(Math.Abs(ink.Left+ink.Width/2-24.5)<0.05&&Math.Abs(ink.Top+ink.Height/2-20)<0.05&&ink.Width<=13.05,"Badge digits are not centered or fit: "+digits);
                    }
                Console.WriteLine("Blank badge header and digit centering checked");
                using(var direct=new MainWindow(argv[0])) {
                    var grid=Private<StudioGrid>(direct,"grid");
                    Require(grid.Rows.Count==7&&grid.CurrentRow!=null&&grid.Columns.Count==4&&grid.Columns[0].HeaderText==""&&grid.Columns[1].HeaderText=="备注","Shared list or column layout failed");
                    Require(Private<Button>(direct,"edit").Enabled&&Private<Button>(direct,"remove").Enabled&&Private<Button>(direct,"connect").Enabled,"Legacy entry is not editable");
                    Require(raw.SequenceEqual(File.ReadAllBytes(argv[0])),"Startup changed the original config");
                }
                string copy=stem+"-copy.ini";File.WriteAllBytes(copy,synthetic);
                var snapshot=Config.ReadLegacy(copy);
                var update=Config.Normalize(new Entry{Host=migrated.Host,Port=migrated.Port,User=migrated.User,Notes="更新备注"},Config.LegacyList);
                var written=Config.SaveLegacy(copy,snapshot.Revision,0,update,null,null);
                Require(written.Entries.Single().Notes==update.Notes&&Config.ReadLegacyPassword(copy,0,written.Entries[0],out admin)=="NEVER_COPY_THIS"&&admin,"Editing dropped password or flags");
                Require(!File.Exists(copy+".bak"),"Configuration save created an unwanted backup");
                bool stale=false;try{Config.SaveLegacy(copy,snapshot.Revision,0,update,"fixture",null);}catch(InvalidDataException){stale=true;}
                Require(stale&&File.ReadAllBytes(copy).SequenceEqual(written.Revision),"A stale revision replaced the file");
                var added=Config.SaveLegacy(copy,written.Revision,-1,x,"合成密码",null);
                Require(added.Entries.Count==2&&Config.ReadLegacyPassword(copy,1,added.Entries[1],out admin)=="合成密码","New password did not roundtrip");
                var reset=Config.SaveLegacy(copy,added.Revision,0,update,"ReplacementFixture",null);
                Require(Config.ReadLegacyPassword(copy,0,reset.Entries[0],out admin)=="ReplacementFixture","Replacement password did not roundtrip");
                var cleared=Config.SaveLegacy(copy,reset.Revision,0,update,"",null);
                Require(string.IsNullOrEmpty(Config.ReadLegacyPassword(copy,0,cleared.Entries[0],out admin)),"Explicit clear did not clear password");
                bool invalid=false;try{Config.SaveLegacy(copy,cleared.Revision,0,update,"fixture|invalid",null);}catch(InvalidDataException){invalid=true;}
                Require(invalid&&File.ReadAllBytes(copy).SequenceEqual(cleared.Revision),"Invalid password modified configuration");
                var removed=Config.SaveLegacy(copy,cleared.Revision,0,null,null,null);
                Require(removed.Entries.Count==1&&Config.ReadLegacyPassword(copy,0,removed.Entries[0],out admin)=="合成密码","Removal touched another record");
                var expected=Encoding.GetEncoding(936).GetBytes("192.0.2.21|3391|test-user|合成密码|=literal\r\n#admin:1\r\n#Start:1\r\n#LoadinPass:<ALSO_NOT_IMPORTED>\r\n");
                var decoded=(byte[])transform.Invoke(null,new object[]{File.ReadAllBytes(copy)});
                Require(expected.SequenceEqual(decoded),"Written record or unchanged metadata does not match legacy byte layout");
                                using(var reopened=new MainWindow(copy)){
                    var fixtureGrid=Private<StudioGrid>(reopened,"grid");
                    Require(fixtureGrid.Rows.Count==1,"Startup did not read the saved shared file");
                    Require((string)Call(reopened,"GetStoredPassword",(Entry)fixtureGrid.CurrentRow.Tag)=="合成密码","On-demand saved password lookup failed");
                    Require(Private<CheckBox>(reopened,"adminMode").Checked&&Private<CheckBox>(reopened,"localDrives").Checked&&Private<ScreenChoice>(reopened,"resolution").SelectedIndex==0,"Default connection options are wrong");
                }
                var created=Config.SaveLegacy(stem+"-new.ini",null,-1,x,"",null);
                Require(created.Entries.Count==1&&Config.SaveLegacy(stem+"-new.ini",created.Revision,0,null,null,null).Entries.Count==0,"New or empty INI failed");
                Console.WriteLine("Shared INI saves without .bak, add/edit/clear password, re-open, byte format and revision checks: passed (temporary fixtures only)");
                string order=stem+"-order.ini";File.WriteAllBytes(order,synthetic);
                var ordered=Config.SaveLegacy(order,Config.ReadLegacy(order).Revision,-1,x,"SecondaryFixture",null);
                var moved=Config.MoveLegacy(order,ordered.Revision,1,0);Require(moved.Entries[0].Host==x.Host&&moved.Entries[1].Host==migrated.Host,"Reorder did not persist");
                Require(Config.ReadLegacyPassword(order,0,moved.Entries[0],out admin)=="SecondaryFixture"&&Config.ReadLegacyPassword(order,1,moved.Entries[1],out admin)=="NEVER_COPY_THIS"&&admin,"Reorder detached password or metadata");
                var noted=Config.SaveLegacyNote(order,moved.Revision,1,"行内备注");Require(noted.Entries[1].Notes=="行内备注"&&noted.Entries[0].Notes==x.Notes,"Inline remark touched another row");
                byte[] decodedNotes=(byte[])transform.Invoke(null,new object[]{noted.Revision});
                Require(Encoding.GetEncoding(936).GetString(decodedNotes)=="192.0.2.21|3391|test-user|SecondaryFixture|=literal\r\nexample.test||管理账号|NEVER_COPY_THIS|行内备注\r\n#admin:1\r\n#Start:1\r\n#LoadinPass:<ALSO_NOT_IMPORTED>\r\n","Inline edit and move did not preserve underlying record bytes");
                using(var reopened=new MainWindow(order)){
                    reopened.StartPosition=FormStartPosition.Manual;reopened.Location=new System.Drawing.Point(-4000,-4000);reopened.ShowInTaskbar=false;reopened.Show();Application.DoEvents();
                    var rg=Private<StudioGrid>(reopened,"grid");var first=(Entry)rg.Rows[0].Tag;Call(reopened,"BeginNote",first);var editor=Private<TextBox>(reopened,"noteEditor");Require(editor!=null,"Inline textbox did not open");editor.Text="界面写入";Require(PressEditorKey(editor,Keys.Enter),"Enter escaped the inline editor");
                    Require(rg.CurrentRow.Index==0,"Enter changed the selected row");
                    Require(Config.ReadLegacy(order).Entries[0].Notes=="界面写入","Inline UI did not save");
                    Call(reopened,"BeginNote",(Entry)rg.Rows[0].Tag);editor=Private<TextBox>(reopened,"noteEditor");editor.Text="不保存";Require(PressEditorKey(editor,Keys.Escape)&&Config.ReadLegacy(order).Entries[0].Notes=="界面写入","Escape changed the note");
                    Call(reopened,"MoveRow",0,1);Require(Config.ReadLegacy(order).Entries[1].Notes=="界面写入","Move UI did not save");
                    var beforeMenu=Config.ReadLegacy(order);var extra=Config.Normalize(new Entry{Host="203.0.113.91",Port=3389,Notes="跨行拖入"},Config.LegacyList);
                    var withMore=Config.SaveLegacy(order,beforeMenu.Revision,-1,extra,"",null);Call(reopened,"ApplyLegacy",withMore);Call(reopened,"ReloadGrid",withMore.Entries[1]);
                    var toTop=Private<ToolStripMenuItem>(reopened,"cmUp");var toBottom=Private<ToolStripMenuItem>(reopened,"cmDown");
                    Require(toTop.Text=="移动到顶层"&&toBottom.Text=="移动到底层","Top/bottom context labels missing");
                    toBottom.PerformClick();Require(Config.ReadLegacy(order).Entries[2].Notes=="界面写入","Context move to bottom failed");
                    toTop.PerformClick();var top=Config.ReadLegacy(order);Require(top.Entries[0].Notes=="界面写入","Context move to top failed");
                    var payload=new DataObject();payload.SetData("RemoteDesktopList.InternalRowMove",false,"row");
                    var nested=typeof(MainWindow).GetNestedType("RowMove",BindingFlags.NonPublic);
                    var move=Activator.CreateInstance(nested,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{0,Private<byte[]>(reopened,"legacyRevision")},null);
                    typeof(MainWindow).GetField("activeDrag",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(reopened,move);
                    var area=rg.GetRowDisplayRectangle(2,false);var drop=rg.PointToScreen(new System.Drawing.Point(rg.Width-6,area.Bottom-2));
                    var argsDrop=new DragEventArgs(payload,1,drop.X,drop.Y,DragDropEffects.Move,DragDropEffects.None);
                    Call(reopened,"DragTarget",rg,argsDrop);Require(argsDrop.Effect==DragDropEffects.Move,"Cross-column row drop was refused");
                    Call(reopened,"DropRow",rg,argsDrop);Require(Config.ReadLegacy(order).Entries[2].Notes=="界面写入","Cross-row drag did not persist");
                }
                string palettePath=stem+"-palette.ini";File.WriteAllBytes(palettePath,synthetic);
                var noColors=Config.SaveLegacy(palettePath,Config.ReadLegacy(palettePath).Revision,-1,x,"SecondaryFixture",null);var pal=Config.SaveTagColor(palettePath,noColors.Revision,0,"indigo");
                Require(pal.Entries[0].TagColor=="indigo"&&pal.Entries[1].TagColor==null,"Default/color isolation failed");
                var rawWithColor=(byte[])transform.Invoke(null,new object[]{pal.Revision});var rawOriginal=(byte[])transform.Invoke(null,new object[]{noColors.Revision});
                Require(rawWithColor.Take(rawOriginal.Length).SequenceEqual(rawOriginal),"Color modified traditional config bytes");
                var paletteMoved=Config.MoveLegacy(palettePath,pal.Revision,0,1);
                Require(paletteMoved.Entries[1].TagColor=="indigo"&&paletteMoved.Entries[0].TagColor==null,"Tag color did not follow a moved line");
                var paletteNote=Config.SaveLegacyNote(palettePath,paletteMoved.Revision,1,"更新备注");
                Require(paletteNote.Entries[1].TagColor=="indigo","Inline note discarded the tag");
                var replacement=paletteNote.Entries[1];replacement.Notes="再次更新";
                var paletteEdited=Config.SaveLegacy(palettePath,paletteNote.Revision,1,replacement,null,null);
                Require(paletteEdited.Entries[1].TagColor=="indigo","Edit dialog discarded the tag");
                using(var ui=new MainWindow(palettePath)){
                    ui.StartPosition=FormStartPosition.Manual;ui.Location=new System.Drawing.Point(-4000,-4000);ui.ShowInTaskbar=false;ui.Show();Application.DoEvents();
                    var g=Private<StudioGrid>(ui,"grid");var statusLabel=Private<Label>(ui,"tip");Require(statusLabel.Text=="2 台服务器","Incorrect default server count");
                    Call(ui,"MoveRow",1,0);
                    Require(statusLabel.Text=="服务器顺序已保存"&&Equals(g.Rows[0].Cells[0].Value,1)&&Equals(g.Rows[1].Cells[0].Value,2),"Move status or row numbers incorrect");
                    g.CurrentCell=g.Rows[1].Cells[1];Require(statusLabel.Text=="2 台服务器","Selecting another server did not restore count");
                    var other=(Entry)g.CurrentRow.Tag;
                    Call(ui,"ShowTagColors",other,new System.Drawing.Point(48,34));Application.DoEvents();
                    var popup=Private<StudioContextMenu>(ui,"colorsMenu");Require(popup.Visible&&popup.Items.Count==1,"Tag menu failed to open separately");
                    var host=(ToolStripControlHost)popup.Items[0];var pick=Named(host.Control,"浅金") as Button;Require(pick!=null,"Tag menu palette is missing");pick.PerformClick();Application.DoEvents();
                    Require(Config.ReadLegacy(palettePath).Entries[1].TagColor=="gold","Color picker did not persist its choice");
                    Require(!Private<StudioContextMenu>(ui,"menu").Items.Cast<ToolStripItem>().Any(m=>m.Text=="标签颜色"),"Original context menu modified");
                }
                string oldExe=argv.Length>1?argv[1]:null;
                if(!string.IsNullOrEmpty(oldExe)&&File.Exists(oldExe)){
                    var oldAssembly=Assembly.LoadFile(Path.GetFullPath(oldExe));var oldConfig=oldAssembly.GetType("RemoteDesktopList.Config",true);
                    var invoke=BindingFlags.NonPublic|BindingFlags.Static;
                    var readOld=oldConfig.GetMethod("ReadLegacy",invoke);var oldParsed=readOld.Invoke(null,new object[]{palettePath});
                    var entries=(System.Collections.IList)oldParsed.GetType().GetField("Entries").GetValue(oldParsed);
                    Require(entries.Count==2,"v1.0.5 cannot read the colored INI");
                    var oldEntry=entries[0];var oldArgs=new object[]{palettePath,0,oldEntry,false};
                    Require((string)oldConfig.GetMethod("ReadLegacyPassword",invoke).Invoke(null,oldArgs)=="NEVER_COPY_THIS","v1.0.5 lost or moved the password");
                    var rev=oldParsed.GetType().GetField("Revision",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(oldParsed);
                    oldConfig.GetMethod("MoveLegacy",invoke).Invoke(null,new object[]{palettePath,rev,0,1});
                    var back=Config.ReadLegacy(palettePath);Require(back.Entries[0].TagColor=="gold"&&back.Entries[1].TagColor=="indigo","v1.0.5 reorder lost tag colors");
                    oldConfig.GetMethod("SaveLegacyNote",invoke).Invoke(null,new object[]{palettePath,back.Revision,1,"旧版编辑备注"});
                    back=Config.ReadLegacy(palettePath);Require(back.Entries[1].Notes=="旧版编辑备注"&&back.Entries[0].TagColor=="gold","v1.0.5 note edit harmed normal records");
                    // The historical build creates its own backup; exclude that fixture from new-build behavior checks.
                    if(File.Exists(palettePath+".bak"))File.Delete(palettePath+".bak");
                    Console.WriteLine("v1.0.5 reads colored INI, reads original password and reorders; changing identity fields in older versions may reset the edited row color.");
                }
                var finalPalette=Config.ReadLegacy(palettePath);
                for(int i=0;i<finalPalette.Entries.Count;i++)finalPalette=Config.SaveTagColor(palettePath,finalPalette.Revision,i,null);
                Require(finalPalette.Entries.All(e=>e.TagColor==null)&&!Encoding.ASCII.GetString((byte[])transform.Invoke(null,new object[]{finalPalette.Revision})).Contains("#RDLTagColors:"),"Default colors should not leave a metadata line");
                Console.WriteLine("Tag save/clear, original bytes, number repaint, count reset, palette click, and compatibility fixtures: passed");
                Require(finalPalette.DarkTheme,"Unconfigured theme was not dark");
                var paletteAgain=Config.SaveTagColor(palettePath,finalPalette.Revision,0,"teal");
                using(var ui=new MainWindow(palettePath)){
                    Require(Private<Settings>(ui,"settings").Dark,"First startup was not dark");
                    Call(ui,"ToggleTheme");Require(!Private<Settings>(ui,"settings").Dark,"Theme did not switch");
                }
                var light=Config.ReadLegacy(palettePath);
                Require(!light.DarkTheme&&light.Entries[0].TagColor=="teal","Saving light changed other metadata");
                using(var ui=new MainWindow(palettePath))Require(!Private<Settings>(ui,"settings").Dark,"Light did not survive restart");
                var themeMove=Config.MoveLegacy(palettePath,light.Revision,0,1);
                Require(!themeMove.DarkTheme&&themeMove.Entries[1].TagColor=="teal","Reordering changed saved theme");
                var themeDark=Config.SaveLegacyTheme(palettePath,themeMove.Revision,true);
                Require(themeDark.DarkTheme&&themeDark.Entries[1].TagColor=="teal"&&!Encoding.ASCII.GetString((byte[])transform.Invoke(null,new object[]{themeDark.Revision})).Contains("#RDLTheme:"),"Restoring dark did not remove light marker");
                var justTheme=Config.SaveLegacyTheme(stem+"-theme.ini",null,false);
                Require(!justTheme.DarkTheme&&justTheme.Entries.Count==0,"Cannot save theme before adding servers");
                Console.WriteLine("Default dark, saved light on restart, tag/row preservation and empty-config theme persistence: passed");
                Console.WriteLine("Cross-row drag, top/bottom and inline remarks persist without changing credentials or metadata: passed");
                bool wrongRecord=false;try {Config.ReadLegacyPassword(stem+".ini",0,x,out admin);}catch(InvalidDataException){wrongRecord=true;}Require(wrongRecord,"Password accepted for a different host record");
                Console.WriteLine("Direct legacy startup without import or file writes: passed");
                using(var form=new MainWindow(stem+"-capture.ini")) {
                    var model=Private<Settings>(form,"settings");model.Dark=true;var view=Private<System.Collections.Generic.List<Entry>>(form,"liveLegacy");view.Clear();view.Add(x);
                    Call(form,"ReloadGrid",x);Call(form,"SetTheme");form.CreateControl();
                    var grid=Private<DataGridView>(form,"grid");Require(grid.Rows.Count==1&&grid.Rows[0].Selected&&grid.Rows[0].Cells[2].Value.ToString()==x.Address,"Server grid did not select fixture");
                    Require(grid.BackgroundColor.R==grid.BackgroundColor.B&&grid.DefaultCellStyle.SelectionBackColor.B>grid.DefaultCellStyle.SelectionBackColor.R,"Dark palette not applied");
                    Require(Named(form,"作者 @Rootkit").Text=="@Rootkit "+Release.Display,"Version not displayed in status bar");
                    var choice=Private<ScreenChoice>(form,"resolution");var compactButton=(Button)Named(choice,"小屏幕 800×600");
                    form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-4000,-4000);form.ShowInTaskbar=false;form.Show();Application.DoEvents();
                    Require(form.ClientSize==new System.Drawing.Size(780,450)&&((StudioGrid)grid).PageRows>=7,"Scheme 1 width, height, or visible row capacity differs");
                    foreach(string name in new[]{"最小化","最大化或还原","关闭"}){
                        var cap=Named(form,name);using(var normal=new System.Drawing.Bitmap(cap.Width,cap.Height))using(var hovered=new System.Drawing.Bitmap(cap.Width,cap.Height)){
                            cap.DrawToBitmap(normal,cap.ClientRectangle);Call(cap,"OnMouseEnter",EventArgs.Empty);cap.DrawToBitmap(hovered,cap.ClientRectangle);Call(cap,"OnMouseLeave",EventArgs.Empty);
                            var expectedHover=name=="最小化"?System.Drawing.Color.FromArgb(168,222,192):name=="关闭"?System.Drawing.Color.FromArgb(242,170,182):System.Drawing.Color.FromArgb(224,181,68);var actualHover=hovered.GetPixel(4,cap.Height/2);Require(normal.GetPixel(4,cap.Height/2)!=actualHover&&actualHover.ToArgb()==expectedHover.ToArgb(),"Unexpected caption hover color: "+name);
                        }
                    }
                    compactButton.PerformClick();Require(choice.SelectedIndex==1,"Segment did not select small screen");((Button)Named(choice,"全屏幕")).PerformClick();
                    Require(choice.SelectedIndex==0&&choice.Parent.AccessibleName=="连接选项"&&Private<Button>(form,"edit").Parent==Private<Button>(form,"connect").Parent,"Connection dock grouping differs from approved design");
                    var editButton=Private<Button>(form,"edit");var removeButton=Private<Button>(form,"remove");var connectButton=Private<Button>(form,"connect");
                    Require(LeftIn(form,choice)<LeftIn(form,editButton)&&LeftIn(form,editButton)<LeftIn(form,removeButton)&&LeftIn(form,removeButton)<LeftIn(form,connectButton),"Connection dock control order incorrect");
                    string capture=Environment.GetEnvironmentVariable("REMOTE_UI_CAPTURE");
                    if(!string.IsNullOrEmpty(capture)){
                        view.Clear();
                        string[] notes={"日常维护","共享文件","运维工作站","测试环境","备用电脑","演示服务器","办公备用"};
                        string[] hosts={"192.0.2.21","192.0.2.34","198.51.100.42","198.51.100.16","203.0.113.17","203.0.113.28","203.0.113.35"};
                        string[] users={"office-user","ops-user","ops-user","test-user","lab-user","demo-user","office-user"};
                        for(int i=0;i<7;i++)view.Add(Config.Normalize(new Entry{Host=hosts[i],Port=i==5?3391:3389,User=users[i],Notes=notes[i]},Config.LegacyList));
                        Call(form,"ReloadGrid",view[0]);var author=Named(form,"作者 @Rootkit");var count=Private<Label>(form,"tip");
                        Require(author.PointToScreen(System.Drawing.Point.Empty).Y==count.PointToScreen(System.Drawing.Point.Empty).Y,"Status labels are vertically misaligned");
                        Require(form.ClientSize==new System.Drawing.Size(780,450)&&grid.RowTemplate.Height==33&&grid.DisplayedRowCount(false)>=7,"Widened layout differs or clips the seventh row: "+form.ClientSize+" grid="+grid.ClientSize+" row="+grid.RowTemplate.Height+" visible="+grid.DisplayedRowCount(false));Capture(form,capture);
                        var mainMenu=Private<StudioContextMenu>(form,"menu");mainMenu.Show(form,new System.Drawing.Point(112,151));Application.DoEvents();
                        using(var bitmap=new System.Drawing.Bitmap(mainMenu.Width,mainMenu.Height)){mainMenu.DrawToBitmap(bitmap,new System.Drawing.Rectangle(0,0,bitmap.Width,bitmap.Height));bitmap.Save(Path.Combine(Path.GetDirectoryName(capture),"右键菜单-实机.png"),System.Drawing.Imaging.ImageFormat.Png);}mainMenu.Close();
                        model.Dark=false;Call(form,"SetTheme");Capture(form,Path.Combine(Path.GetDirectoryName(capture),"浅色主界面-实机.png"));model.Dark=true;Call(form,"SetTheme");
                        var shownEntry=view[0];var dir=Path.GetDirectoryName(capture);
                        foreach(bool remove in new[]{false,true})using(var prompt=(Form)Call(form,"StudioDialog",remove?"移除服务器":"连接服务器",465,remove?218:285,Call(form,"ServerSummary",shownEntry,remove?null:"全屏幕　·　强制登录模式　·　共享本地磁盘",remove?"只移除共用配置里的记录，不会修改远程服务器本身。":"远程电脑可访问允许重定向的本地磁盘，请仅连接你信任的服务器。"),remove?"使用同一份旧配置的程序也会受影响":"由 Windows 远程桌面打开",remove?"移除":"打开远程桌面",remove))Capture(prompt,Path.Combine(dir,remove?"移除确认-实机.png":"连接确认-实机.png"));
                        using(var preview=(Form)Call(form,"BuildImportPreview",view.Take(2).ToList(),1,0,0))Capture(preview,Path.Combine(dir,"导入预览-实机.png"));
                    }
                    var source=view[0];
                    foreach(bool adding in new[]{false,true})using(var d=(Form)Call(form,"BuildEditor",adding?null:source,adding?"":"DemoPass-800x600")){
                        var account=(TextBox)Named(d,"账号");var password=(TextBox)Named(d,"密码");var address=(TextBox)Named(d,"服务器地址");var port=(TextBox)Named(d,"端口");
                        Require(account.Text==(adding?"administrator":source.User)&&password.Text==(adding?"":"DemoPass-800x600")&&!password.UseSystemPasswordChar,"Editor account/password values incorrect");
                        Require(port.Text==(adding?"3389":source.Port.ToString())&&address.Text==(adding?"":source.Host),"Editor endpoint defaults incorrect");
                        d.StartPosition=FormStartPosition.Manual;d.Location=new System.Drawing.Point(-4000,-4000);d.ShowInTaskbar=false;d.Show();Application.DoEvents();
                        if(!string.IsNullOrEmpty(capture))Capture(d,Path.Combine(Path.GetDirectoryName(capture),adding?"C-新增服务器-实机.png":"C-编辑服务器-实机.png"));
                        Require(d.PointToClient(address.PointToScreen(System.Drawing.Point.Empty)).Y==d.PointToClient(port.PointToScreen(System.Drawing.Point.Empty)).Y&& LeftIn(d,address)<LeftIn(d,port),"Address and port are not arranged side by side");
                        d.Hide();
                    }
                    for(int i=0;i<10;i++)view.Add(Config.Normalize(new Entry{Host="192.0.2."+(40+i),Port=3389,Notes="测试服务器 "+(i+1)},"默认列表"));
                    Call(form,"ReloadGrid",view[0]);
                    var dragType=typeof(MainWindow).GetNestedType("RowMove",BindingFlags.NonPublic);
                    var active=Activator.CreateInstance(dragType,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{0,null},null);
                    var dragField=typeof(MainWindow).GetField("activeDrag",BindingFlags.Instance|BindingFlags.NonPublic);dragField.SetValue(form,active);
                    var pointer=typeof(MainWindow).GetField("dragPointer",BindingFlags.Instance|BindingFlags.NonPublic);pointer.SetValue(form,new System.Drawing.Point(25,grid.ClientSize.Height-3));
                    Call(form,"AdvanceDragScroll");Require(((StudioGrid)grid).ScrollPosition>0,"Dragging near bottom did not auto-scroll");
                    pointer.SetValue(form,new System.Drawing.Point(25,grid.ColumnHeadersHeight+2));Call(form,"AdvanceDragScroll");Require(((StudioGrid)grid).ScrollPosition==0,"Dragging near top did not auto-scroll");
                    dragField.SetValue(form,null);Call(form,"SetDrop",-1);
                    var sc=(StudioGrid)grid;Require(sc.ScrollEnd>0&&sc.ScrollControl.Visible,"Overflow did not activate the themed scrollbar");sc.SetScrollPosition(2);Require(sc.ScrollPosition==2,"Themed scrollbar could not move the grid");sc.SetScrollPosition(0);
                    form.Hide();
                    model.Dark=false;Call(form,"SetTheme");Require(grid.BackgroundColor.R==255,"Light palette not applied");
                    Private<TextBox>(form,"search").Text="not matched";Require(grid.Rows.Count==0,"Search did not filter fixture");
                }
                Console.WriteLine("Version label, caption hover, drag auto-scroll, resolution and edit form checks: passed");
                Require(File.ReadAllBytes(stem+".ini").SequenceEqual(synthetic)&&File.ReadAllBytes(argv[0]).SequenceEqual(raw),"Read-only legacy operation wrote to source");
                string native=stem+"-session.rdp";
                Config.WriteSessionRdp(native,x,null);
                string[] rdpLines=File.ReadAllLines(native);
                Require(rdpLines.Contains("smart sizing:i:0")&&rdpLines.Contains("screen mode id:i:2")&&rdpLines.Contains("session bpp:i:32")&&rdpLines.Contains("authentication level:i:2")&&rdpLines.Contains("redirectclipboard:i:1")&&rdpLines.Contains("drivestoredirect:s:"),"Native RDP display/clipboard options missing");
                Require(rdpLines.Contains("prompt for credentials:i:1")&&!rdpLines.Any(line=>line.StartsWith("password 51:b:")),"Native manual fallback not password-free");
                string compact=stem+"-compact.rdp";Config.WriteSessionRdp(compact,x,null,true,true);
                var small=File.ReadAllLines(compact);
                Require(small.Contains("screen mode id:i:1")&&small.Contains("desktopwidth:i:800")&&small.Contains("desktopheight:i:600")&&small.Contains("drivestoredirect:s:*")&&small.Contains("authentication level:i:2"),"Small window or local drive settings missing");
                Require(NativeRdp.Arguments(compact,true,true).EndsWith(" /admin /w:800 /h:600")&&NativeRdp.Arguments(compact,false,false).EndsWith(" /f")&&!NativeRdp.Arguments(compact,false,false).Contains("/admin"),"Native session flags incorrect");
                Console.WriteLine("On-demand password lookup and native window/full-screen, admin and drive options: passed");
                File.Delete(native);
                try {
                    Config.WriteSessionRdp(native,x,"SyntheticFixtureOnly");
                    rdpLines=File.ReadAllLines(native);
                    string hex=rdpLines.Single(line=>line.StartsWith("password 51:b:")).Substring("password 51:b:".Length);
                    var bytes=Enumerable.Range(0,hex.Length/2).Select(i=>Convert.ToByte(hex.Substring(i*2,2),16)).ToArray();
                    Require(rdpLines.Contains("prompt for credentials:i:0") && Encoding.Unicode.GetString(System.Security.Cryptography.ProtectedData.Unprotect(bytes,null,System.Security.Cryptography.DataProtectionScope.CurrentUser))=="SyntheticFixtureOnly","Native RDP DPAPI encoding failed");
                    Console.WriteLine("Native MSTSC local DPAPI roundtrip: passed (no network connection made)");
                } catch(System.Security.Cryptography.CryptographicException){
                    Require(!File.Exists(native),"DPAPI failure left behind a session file");
                    Console.WriteLine("Native MSTSC DPAPI roundtrip: unavailable under this execution account; manual prompt fallback verified");
                }
                foreach(string suffix in new[]{"-copy.ini","-new.ini","-order.ini","-palette.ini","-theme.ini"})Require(!File.Exists(stem+suffix+".bak"),"Unexpected backup file: "+suffix);
                return 0;
            } catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
            finally {foreach(var p in new[]{json,csv,rdp,stem+"-release-fixture.ini",stem+".ini",stem+"-session.rdp",stem+"-compact.rdp",stem+"-copy.ini",stem+"-copy.ini.bak",stem+"-new.ini",stem+"-new.ini.bak",stem+"-order.ini",stem+"-order.ini.bak",stem+"-palette.ini",stem+"-palette.ini.bak",stem+"-theme.ini",stem+"-theme.ini.bak"})if(File.Exists(p))File.Delete(p);}
        }
    }
}
