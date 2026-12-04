using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RemoteDesktopList {
    internal static class Program {
        [STAThread] static void Main() {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainWindow());
        }
    }
    internal sealed class Palette {
        internal readonly Color Canvas, Surface, Head, Line, Text, Muted, Select, Accent, Blue, Hover;
        internal Palette(bool dark) {
            Canvas = C(dark ? 0x131313 : 0xffffff); Surface = C(dark ? 0x151515 : 0xffffff);
            Head = C(dark ? 0x191919 : 0xf1f5fa); Line = C(dark ? 0x383838 : 0xd7e1ed);
            Text = C(dark ? 0xf1f0ee : 0x16263a); Muted = C(dark ? 0xb0adaa : 0x516279);
            Select = C(dark ? 0x192c45 : 0xe5eeff); Accent = C(dark ? 0x7db5ff : 0x2359c3);
            Blue = C(dark ? 0x2462cd : 0x2359c3); Hover = C(dark ? 0x222222 : 0xf2f6fc);
        }
        static Color C(int v) { return Color.FromArgb((v >> 16) & 255, (v >> 8) & 255, v & 255); }
        internal void Apply(Control control) { Apply(control, false); }
        void Apply(Control control, bool inHead) {
            control.ForeColor = Text;
            inHead = inHead || control is StatusStrip || Equals(control.Tag, "head"); control.BackColor = inHead ? Head : Surface;
            if(Equals(control.Tag,"selected")||control.Parent!=null&&Equals(control.Parent.Tag,"selected"))control.BackColor=Select;
            var button = control as Button;
            if (button != null) {
                button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderColor = Line;
                button.FlatAppearance.MouseOverBackColor = Hover; button.FlatAppearance.MouseDownBackColor = Select;
                button.UseVisualStyleBackColor = false;
                if (Equals(button.Tag, "primary")) { button.BackColor = Blue; button.ForeColor = Color.White; button.FlatAppearance.BorderColor = Blue; button.FlatAppearance.MouseOverBackColor = Color.FromArgb(44,111,223); }
            }
            var studio=control as StudioButton;if(studio!=null){studio.Paints=this;studio.Invalidate();}
            var choice=control as Choice;if(choice!=null){choice.Paints=this;choice.Invalidate();}
            var search=control as StudioSearch;if(search!=null){search.Paints=this;search.Invalidate();}
            var scroll=control as StudioScroll;if(scroll!=null){scroll.Paints=this;scroll.Invalidate();}
            var surface=control as StudioSurface;if(surface!=null){surface.Paints=this;surface.Invalidate();}
            var toggle=control as StudioToggle;if(toggle!=null){toggle.Paints=this;toggle.Invalidate();}
            var sizes=control as ScreenChoice;if(sizes!=null){sizes.Paints=this;sizes.Invalidate();}
            if(control.Parent is StudioSearch&&((StudioSearch)control.Parent).FieldStyle)control.BackColor=Head;
            if (Equals(control.Tag, "muted")) control.ForeColor = Muted;
            foreach (Control child in control.Controls) Apply(child, inHead);
        }
        internal void Grid(DataGridView g) {
            g.EnableHeadersVisualStyles = false; g.BackgroundColor = Canvas; g.GridColor = Line;
            var standard = new DataGridViewCellStyle { BackColor = Surface, ForeColor = Text, SelectionBackColor = Select, SelectionForeColor = Text, Padding = new Padding(8,0,2,0) };
            g.DefaultCellStyle = standard; g.RowsDefaultCellStyle = standard;
            g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Head, ForeColor = Muted, SelectionBackColor = Head, SelectionForeColor = Muted, Padding = new Padding(8,0,2,0) };
        }
    }
    internal sealed class MainWindow : Form {
        readonly TextBox search = new TextBox { Width=224, BorderStyle=BorderStyle.FixedSingle, AccessibleName="搜索服务器" };
        readonly Label selection = Label("没有选中服务器", true);
        readonly Label tip = Label("", true);
        readonly CheckBox localDrives=Option("连接本地磁盘"), adminMode=Option("强制登录模式");
        readonly ScreenChoice resolution=new ScreenChoice();
        readonly StudioButton theme=new StudioButton{Width=63,Height=28,Margin=new Padding(4,0,6,0),AccessibleName="切换深浅色"};
        readonly Button edit = ActionButton("编辑", 43), remove = ActionButton("移除", 43), connect = ActionButton("连接", 56, true);
        readonly StudioGrid grid = CreateGrid(new[] { "", "备注", "服务器地址", "账号" }, new float[] {7,31,38,24});
        readonly StudioContextMenu menu=new StudioContextMenu();
        readonly StudioContextMenu colorsMenu=new StudioContextMenu();
        Entry lastSelected;
        readonly ToolStripMenuItem cmConnect = new ToolStripMenuItem("连接服务器"), cmEdit = new ToolStripMenuItem("编辑服务器"), cmRemove = new ToolStripMenuItem("移除服务器");
        readonly ToolStripMenuItem cmNote=new ToolStripMenuItem("修改备注"),cmUp=new ToolStripMenuItem("移动到顶层"),cmDown=new ToolStripMenuItem("移动到底层");
        Point dragStart;int dragIndex=-1,dropMark=-1;TextBox noteEditor;RowMove activeDrag;
        readonly Timer dragScroll=new Timer{Interval=105};
        Point dragPointer;
        const string MoveFormat="RemoteDesktopList.InternalRowMove";
        Settings settings; Palette paint;
        readonly string legacyPath;
        List<Entry> liveLegacy=new List<Entry>();
        bool legacyLoaded;
        readonly Timer legacyRefresh=new Timer {Interval=1200};
        DateTime legacyStamp; long legacyLength;
        byte[] legacyRevision;
        IEnumerable<Entry> AllEntries {get{return liveLegacy;}}
        static string Endpoint(Entry e){return e.Host.ToLowerInvariant()+"\n"+e.Port.ToString(CultureInfo.InvariantCulture)+"\n"+e.User;}
        string startupWarning;bool changing;
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wParam,string lParam);
        [DllImport("user32.dll",EntryPoint="SendMessageW")] static extern IntPtr SendMessageRaw(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam);
        internal MainWindow() : this(Path.Combine(Application.StartupPath,"dhacker.ini")) {}
        internal MainWindow(string legacyFile) {
            legacyPath=legacyFile;
            Text="远程连接"; FormBorderStyle=FormBorderStyle.None;ClientSize=new Size(780,450);MinimumSize=new Size(670,449);StartPosition=FormStartPosition.CenterScreen;
            Font=new Font("Microsoft YaHei UI", 9F); AutoScaleMode=AutoScaleMode.Font;
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            settings=Config.New();settings.Dark=true;
            if(File.Exists(legacyPath)) {
                try {ApplyLegacy(Config.ReadLegacy(legacyPath));}
                catch {startupWarning=(startupWarning==null?"":startupWarning+"\r\n")+"无法读取同目录的 dhacker.ini。旧文件未改动。";}
            }
            var root=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=6, Padding=new Padding(1), Margin=Padding.Empty };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach(int height in new[]{39,46,9,0,59,28})root.RowStyles.Add(new RowStyle(height==0?SizeType.Percent:SizeType.Absolute,height==0?100:height));
            var import=ActionButton("导入…",65);var export=ActionButton("导出…",65);var add=ActionButton("＋ 新增服务器",105);
            StudioButton min=Caption("─","最小化"),max=Caption("□","最大化或还原"),close=Caption("×","关闭");
            Resize+=delegate{max.Glyph=WindowState==FormWindowState.Maximized?"restore":"max";max.Invalidate();};
            min.Click+=delegate{WindowState=FormWindowState.Minimized;};max.Click+=delegate{ToggleMaximize();};close.Click+=delegate{Close();};
            var logo=new PictureBox {Size=new Size(24,24),Image=Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom,Margin=new Padding(2,3,7,0),AccessibleName="远程连接图标"};
            var captionName=Label("远程连接",false);captionName.Font=new Font(Font,FontStyle.Bold);captionName.Margin=new Padding(0,8,0,0);
            var system=new StudioSurface{Width=94,Height=29,Margin=Padding.Empty};system.Controls.Add(Flow(false,min,max,close));system.Controls[0].Location=new Point(3,1);
            var brand=Flow(false,logo,captionName);var caption=Pair(brand,Flow(true,system,theme));caption.Tag="head";caption.Padding=new Padding(12,0,9,0);
            MouseEventHandler drag=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left&&e.Clicks==2){ToggleMaximize();return;}if(e.Button==MouseButtons.Left){ReleaseCapture();SendMessageRaw(Handle,0xA1,new IntPtr(2),IntPtr.Zero);}};
            caption.MouseDown+=drag;brand.MouseDown+=drag;logo.MouseDown+=drag;captionName.MouseDown+=drag;
            var allTitle=Label("全部服务器",false);allTitle.Font=new Font(Font,FontStyle.Bold);
            var find=new StudioSearch(search){Width=175};
            var top=Pair(Flow(false,allTitle,import,export),Flow(true,add,find));top.Padding=new Padding(12,0,12,0);
            top.Paint+=delegate(object sender,PaintEventArgs e){if(paint!=null)using(var pen=new Pen(paint.Line))e.Graphics.DrawLine(pen,0,top.Height-1,top.Width,top.Height-1);};
            search.HandleCreated+=delegate{SendMessage(search.Handle,0x1501,IntPtr.Zero,"搜索备注、地址、账号");};
            var foot=new StudioSurface{Dock=DockStyle.Fill,Header=true,Tag="head",Margin=new Padding(12,7,12,7),Padding=new Padding(6,1,6,1),AccessibleName="底部连接控制台"};
            var footLayout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
            footLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));footLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var divider=new Label{Text="│",AutoSize=true,Tag="muted",Margin=new Padding(3,9,2,0)};
            var options=Flow(false,Label("分辨率",true),resolution,divider,localDrives,adminMode);options.AccessibleName="连接选项";
            var actions=Flow(true,connect,remove,edit);actions.AccessibleName="服务器操作";
            footLayout.Controls.Add(options,0,0);footLayout.Controls.Add(actions,1,0);foot.Controls.Add(footLayout);
            var author=new Label{Text="@Rootkit "+Release.Display,AutoSize=true,Margin=new Padding(3,0,12,0),Font=new Font(Font,FontStyle.Bold),AccessibleName="作者 @Rootkit"};
            tip.Margin=new Padding(3,0,7,0);selection.Margin=tip.Margin;
            var status=Pair(Flow(false,author,tip),Flow(true,selection));status.Tag="head";status.Padding=new Padding(12,0,12,0);
            var border=new StudioSurface{Dock=DockStyle.Fill,Margin=new Padding(12,0,12,0),Padding=new Padding(1)};
            grid.Columns[0].AutoSizeMode=DataGridViewAutoSizeColumnMode.None;grid.Columns[0].MinimumWidth=42;grid.Columns[0].Width=48;grid.Columns[0].Resizable=DataGridViewTriState.False;grid.Columns[0].HeaderCell.Style.Alignment=DataGridViewContentAlignment.MiddleCenter;grid.Columns[0].HeaderCell.Style.Padding=Padding.Empty;
            grid.Columns[2].DefaultCellStyle.Font=new Font("Consolas",9F);
            grid.ScrollBars=ScrollBars.None;var scroll=new StudioScroll(grid);
            border.Controls.Add(grid);border.Controls.Add(scroll);
            root.Controls.Add(caption,0,0);root.Controls.Add(top,0,1);root.Controls.Add(border,0,3);root.Controls.Add(foot,0,4);root.Controls.Add(status,0,5);Controls.Add(root);
            root.Paint+=delegate(object sender,PaintEventArgs e){if(paint!=null)using(var pen=new Pen(paint.Line))e.Graphics.DrawRectangle(pen,0,0,root.Width-1,root.Height-1);};
            grid.RowPostPaint+=delegate(object sender, DataGridViewRowPostPaintEventArgs e) {
                if(paint!=null&&grid.Rows[e.RowIndex].Selected)using(var brush=new SolidBrush(paint.Accent))e.Graphics.FillRectangle(brush,e.RowBounds.X,e.RowBounds.Y,3,e.RowBounds.Height);
                if(paint!=null&&(dropMark==e.RowIndex||dropMark==grid.RowCount&&e.RowIndex==grid.RowCount-1))using(var pen=new Pen(paint.Accent,2))e.Graphics.DrawLine(pen,0,dropMark==grid.RowCount?e.RowBounds.Bottom-2:e.RowBounds.Top+1,grid.Width,dropMark==grid.RowCount?e.RowBounds.Bottom-2:e.RowBounds.Top+1);
            };
            grid.CellPainting+=PaintBadge;
            grid.CellMouseClick+=delegate(object sender,DataGridViewCellMouseEventArgs e){if(e.Button==MouseButtons.Left&&e.RowIndex>=0&&e.ColumnIndex==0){var box=grid.GetCellDisplayRectangle(0,e.RowIndex,true);if(BadgeBounds(new Rectangle(0,0,box.Width,box.Height)).Contains(e.X,e.Y))ShowTagColors((Entry)grid.Rows[e.RowIndex].Tag,new Point(box.Left+box.Width-4,box.Top));}};
            grid.ContextMenuStrip=menu; menu.Items.AddRange(new ToolStripItem[]{cmConnect,cmEdit,cmNote,cmUp,cmDown,new ToolStripSeparator(),cmRemove});
            menu.Padding=new Padding(5);menu.ShowImageMargin=true;cmNote.ShortcutKeyDisplayString="F2";
            import.Click+=delegate { Import(); }; export.Click+=delegate { Export(); };
            add.Click+=delegate { Edit(null); }; edit.Click+=delegate { if(Current!=null) Edit(Current); }; remove.Click+=delegate { Remove(); }; connect.Click+=delegate { Connect(); };
            theme.Click+=delegate{ToggleTheme();};
            cmConnect.Click+=delegate { if(IsHandleCreated)BeginInvoke(new Action(Connect)); }; cmEdit.Click+=delegate { if(Current!=null) Edit(Current); }; cmRemove.Click+=delegate { Remove(); };
            search.TextChanged+=delegate{if(!changing)ReloadGrid(Current);};
            grid.CurrentCellChanged+=delegate { if(!changing) UpdateSelection(); };
            cmNote.Click+=delegate{BeginNote(Current);};cmUp.Click+=delegate{MoveToEdge(true);};cmDown.Click+=delegate{MoveToEdge(false);};
            grid.CellDoubleClick+=delegate(object sender,DataGridViewCellEventArgs e){if(e.RowIndex<0)return;var entry=(Entry)grid.Rows[e.RowIndex].Tag;if(e.ColumnIndex==1)BeginNote(entry);else if(e.ColumnIndex>1)Connect();};
            grid.CellMouseDown+=delegate(object sender,DataGridViewCellMouseEventArgs e){if(e.Button==MouseButtons.Right&&e.RowIndex>=0)grid.CurrentCell=grid.Rows[e.RowIndex].Cells[0];};
            grid.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(noteEditor!=null||Current==null)return;
                if(e.KeyCode==Keys.Space&&grid.CurrentCell.ColumnIndex==0){var box=grid.GetCellDisplayRectangle(0,grid.CurrentCell.RowIndex,true);ShowTagColors(Current,new Point(box.Right-4,box.Top));}else if(e.KeyCode==Keys.F2)BeginNote(Current);else if(e.Alt&&(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down))MoveSelected(e.KeyCode==Keys.Up?-1:1);else if(e.KeyCode==Keys.Enter)Connect();else return;
                e.Handled=true;e.SuppressKeyPress=true;
            };
            menu.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e){int i=liveLegacy.IndexOf(Current);e.Cancel=i<0;cmUp.Enabled=i>0&&search.Text.Trim().Length==0;cmDown.Enabled=i>=0&&i<liveLegacy.Count-1&&search.Text.Trim().Length==0;};
            grid.MouseDown+=delegate(object sender,MouseEventArgs e){
                dragIndex=-1;if(e.Button!=MouseButtons.Left||search.Text.Trim().Length>0||noteEditor!=null)return;
                var cell=grid.HitTest(e.X,e.Y);if(cell.RowIndex<0||cell.Type!=DataGridViewHitTestType.Cell)return;
                dragIndex=liveLegacy.IndexOf((Entry)grid.Rows[cell.RowIndex].Tag);dragStart=e.Location;
            };
            grid.MouseUp+=delegate{dragIndex=-1;};
            grid.MouseMove+=delegate(object sender,MouseEventArgs e){
                if((e.Button&MouseButtons.Left)==0||dragIndex<0)return;
                var distance=SystemInformation.DragSize;
                if(Math.Abs(e.X-dragStart.X)<Math.Max(3,distance.Width/2)&&Math.Abs(e.Y-dragStart.Y)<Math.Max(3,distance.Height/2))return;
                int source=dragIndex;dragIndex=-1;activeDrag=new RowMove(source,legacyRevision);
                try{var data=new DataObject();data.SetData(MoveFormat,false,"row");grid.DoDragDrop(data,DragDropEffects.Move);}
                finally{activeDrag=null;dragScroll.Stop();SetDrop(-1);}
            };
            foreach(var surface in new Control[]{grid,border,scroll}){
                surface.AllowDrop=true;surface.DragEnter+=DragTarget;surface.DragOver+=DragTarget;
                surface.DragLeave+=delegate{dragScroll.Stop();SetDrop(-1);};surface.DragDrop+=DropRow;
            }
            dragScroll.Tick+=delegate{AdvanceDragScroll();};
            grid.Scroll+=delegate{EndNote(false);};grid.SizeChanged+=delegate{if(noteEditor!=null)PlaceNote();};
            ReloadGrid(null); SetTheme();
            Shown+=delegate {NativeRdp.Prune();legacyRefresh.Start();if(startupWarning!=null)Error(startupWarning);};
            FormClosed+=delegate{legacyRefresh.Dispose();dragScroll.Dispose();colorsMenu.Dispose();};legacyRefresh.Tick+=delegate{MonitorLegacy();};
        }
        static CheckBox Option(string name){return new StudioToggle{Text=name,Checked=true,AccessibleName=name};}
        static Label Label(string text, bool muted) { return new Label { AutoSize=true, Text=text, Tag=muted?"muted":null, Margin=new Padding(3,8,7,0) }; }
        static Button ActionButton(string text,int width,bool primary=false) { return new StudioButton { Text=text,Width=width,Height=34,Margin=new Padding(3,2,3,2),Tag=primary?"primary":null }; }
        static FlowLayoutPanel Flow(bool right,params Control[] items) { var f=new FlowLayoutPanel { AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=false,FlowDirection=right?FlowDirection.RightToLeft:FlowDirection.LeftToRight,Anchor=right?AnchorStyles.Right:AnchorStyles.Left,Margin=Padding.Empty }; f.Controls.AddRange(items); return f; }
        static TableLayoutPanel Pair(Control l,Control r) { var p=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty }; p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,52));p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,48));p.Controls.Add(l,0,0);p.Controls.Add(r,1,0);return p; }
        static StudioGrid CreateGrid(string[] headers,float[] weights) {
            var g=new StudioGrid { Dock=DockStyle.Fill,Margin=Padding.Empty,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,SelectionMode=DataGridViewSelectionMode.FullRowSelect,ReadOnly=true,MultiSelect=false,RowHeadersVisible=false,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,BorderStyle=BorderStyle.None,CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None,ColumnHeadersHeight=34,ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing };
            g.RowTemplate.Height=33;
            for(int c=0;c<headers.Length;c++)g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText=headers[c],FillWeight=weights[c],MinimumWidth=66,SortMode=DataGridViewColumnSortMode.NotSortable });return g;
        }
        static StudioButton Caption(string text,string name){return new StudioButton{Text=text,Width=27,Height=26,Margin=new Padding(1,0,1,0),CaptionButton=true,AccessibleName=name,Glyph=text=="─"?"min":text=="□"?"max":"close"};}
        void ToggleMaximize(){MaximizedBounds=Screen.FromControl(this).WorkingArea;WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;}
        protected override void WndProc(ref Message m){
            base.WndProc(ref m);
            if(m.Msg!=0x84||WindowState!=FormWindowState.Normal||m.Result!=new IntPtr(1))return;
            int c=m.LParam.ToInt32();Point pt=PointToClient(new Point((short)(c&0xffff),(short)(c>>16)));
            bool l=pt.X<6,r=pt.X>=ClientSize.Width-6,t=pt.Y<6,b=pt.Y>=ClientSize.Height-6;
            int hit=t?(l?13:r?14:12):b?(l?16:r?17:15):(l?10:r?11:1);m.Result=new IntPtr(hit);
        }
        void SetTheme() {
            paint=new Palette(settings.Dark); paint.Apply(this); paint.Grid(grid); paint.Apply(menu); menu.Renderer=new RowMenuRenderer(paint);
            foreach(ToolStripItem item in menu.Items){item.ForeColor=item==cmRemove?(settings.Dark?Color.LightCoral:Color.DarkRed):paint.Text;item.Padding=new Padding(2,3,7,3);}
            for(int i=0;i<menu.Items.Count;i++){var item=menu.Items[i] as ToolStripMenuItem;if(item==null)continue;var previous=item.Image;item.Image=MenuIcon(new[]{"screen","edit","edit","up","down","","bin"}[i],item.ForeColor);if(previous!=null)previous.Dispose();}
            theme.Text=settings.Dark?"浅色":"深色";theme.Glyph=settings.Dark?"sun":"moon";theme.AccessibleName="切换"+theme.Text;Invalidate(true);
        }
        static Bitmap MenuIcon(string key,Color color){
            var bmp=new Bitmap(16,16);using(var g=Graphics.FromImage(bmp))using(var pen=new Pen(color,1.2f)){
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                pen.StartCap=pen.EndCap=System.Drawing.Drawing2D.LineCap.Round;
                if(key=="screen"){g.DrawRectangle(pen,2,3,12,8);g.DrawLine(pen,8,11,8,14);g.DrawLine(pen,5,14,11,14);}
                else if(key=="edit"){g.DrawPolygon(pen,new[]{new Point(3,10),new Point(11,2),new Point(14,5),new Point(6,13),new Point(3,13)});g.DrawLine(pen,9,4,12,7);}
                else if(key=="bin"){g.DrawLine(pen,3,5,13,5);g.DrawRectangle(pen,5,5,6,8);g.DrawLine(pen,6,3,10,3);}
                else {int offset=key=="up"?1:-1;g.DrawLines(pen,new[]{new Point(4,8+2*offset),new Point(8,8-2*offset),new Point(12,8+2*offset)});}
            }return bmp;
        }
        sealed class RowMenuRenderer:ToolStripProfessionalRenderer {
            readonly Palette p;
            internal RowMenuRenderer(Palette palette):base(new MenuColors(palette)){p=palette;RoundedEdges=false;}
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(p.Head);}
            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
                if(!e.Item.Selected||!e.Item.Enabled)return;
                using(var path=Chrome.Rounded(new Rectangle(1,0,e.Item.Width-2,e.Item.Height-1),4))using(var fill=new SolidBrush(p.Select)){e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;e.Graphics.FillPath(fill,path);}
            }
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
                var r=e.ToolStrip.ClientRectangle;if(r.Width<16||r.Height<16)return;
                using(var path=Chrome.Rounded(new Rectangle(0,0,r.Width-1,r.Height-1),7))using(var stroke=new Pen(p.Line)){e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;e.Graphics.DrawPath(stroke,path);}
            }
            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){using(var line=new Pen(p.Line))e.Graphics.DrawLine(line,4,e.Item.Height/2,e.Item.Width-6,e.Item.Height/2);}
        }
        sealed class MenuColors : ProfessionalColorTable {
            readonly Palette p;internal MenuColors(Palette x) {p=x;UseSystemColors=false;}
            public override Color ToolStripDropDownBackground {get{return p.Surface;}}
            public override Color ImageMarginGradientBegin {get{return p.Surface;}}
            public override Color ImageMarginGradientMiddle {get{return p.Surface;}}
            public override Color ImageMarginGradientEnd {get{return p.Surface;}}
            public override Color MenuBorder {get{return p.Line;}}
            public override Color MenuItemBorder {get{return p.Accent;}}
            public override Color MenuItemSelected {get{return p.Select;}}
        }
        string ServerCount(){return liveLegacy.Count.ToString(CultureInfo.InvariantCulture)+" 台服务器";}
        static Rectangle BadgeBounds(Rectangle cell){return new Rectangle(cell.Left+(cell.Width-29)/2,cell.Top+(cell.Height-22)/2,29,22);}
        static readonly int[] TagBackground={0x6E72F5,0x2E7CF6,0x16A3A3,0x3DB36B,0xF08A3E,0xE5537A,0xFFE099,0x3B3F87,0x16458C,0x12595B,0x205E38,0x864419,0x822D4A,0x664919};
        static readonly string[] TagNames={"蓝紫","亮蓝","青绿","草绿","橙色","玫粉","浅金","深蓝紫","靛蓝","深青绿","深草绿","焦橙","深玫粉","琥珀"};
        Color BadgeColor(string key){int i=Array.IndexOf(Config.TagColors,key);return i<0?(settings.Dark?Color.FromArgb(48,48,48):Color.FromArgb(231,237,245)):Color.FromArgb(unchecked((int)0xff000000)|TagBackground[i]);}
        void PaintBadge(object sender,DataGridViewCellPaintingEventArgs e){
            if(e.RowIndex<0||e.ColumnIndex!=0||paint==null)return;var entry=grid.Rows[e.RowIndex].Tag as Entry;if(entry==null)return;
            e.Paint(e.ClipBounds,DataGridViewPaintParts.Background|DataGridViewPaintParts.Border|DataGridViewPaintParts.SelectionBackground);
            var r=BadgeBounds(e.CellBounds);
            var neutral=settings.Dark?Color.FromArgb(48,48,52):Color.FromArgb(237,240,245);
            var tone=entry.TagColor==null?(settings.Dark?Color.FromArgb(130,129,138):Color.FromArgb(146,154,170)):BadgeColor(entry.TagColor);
            // Keep the numeral neutral and let the accent stripe carry most of the color.
            var back=entry.TagColor==null?neutral:Blend(neutral,tone,settings.Dark?0.25f:0.20f);
            var stripe=new Rectangle(r.Left+4,r.Top+4,3,r.Height-8);
            var digitArea=new Rectangle(r.Left+9,r.Top,r.Width-12,r.Height);
            var state=e.Graphics.Save();e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var shape=Chrome.Rounded(r,4))using(var fill=new SolidBrush(back))e.Graphics.FillPath(fill,shape);
            using(var shape=Chrome.Rounded(stripe,1))using(var fill=new SolidBrush(tone))e.Graphics.FillPath(fill,shape);
            string value=Convert.ToString(e.Value,CultureInfo.InvariantCulture);
            using(var glyph=BadgeGlyph(value,grid.Font.FontFamily,digitArea))using(var ink=new SolidBrush(paint.Text))e.Graphics.FillPath(ink,glyph);
            e.Graphics.Restore(state);e.Handled=true;
        }
        static Color Blend(Color start,Color end,float amount){return Color.FromArgb((int)(start.R+(end.R-start.R)*amount),(int)(start.G+(end.G-start.G)*amount),(int)(start.B+(end.B-start.B)*amount));}
        internal static System.Drawing.Drawing2D.GraphicsPath BadgeGlyph(string value,FontFamily family,Rectangle circle){
            var glyph=new System.Drawing.Drawing2D.GraphicsPath();
            if(string.IsNullOrEmpty(value))return glyph;
            glyph.AddString(value,family,(int)FontStyle.Bold,circle.Height*(value.Length<=2?0.49f:0.38f),PointF.Empty,StringFormat.GenericTypographic);
            var bounds=glyph.GetBounds();
            if(bounds.IsEmpty)return glyph;
            float scale=Math.Min(1f,(circle.Width-4f)/bounds.Width);
            using(var position=new System.Drawing.Drawing2D.Matrix(scale,0,0,scale,
                circle.Left+circle.Width/2f-(bounds.Left+bounds.Width/2f)*scale,
                circle.Top+circle.Height/2f-(bounds.Top+bounds.Height/2f)*scale))glyph.Transform(position);
            return glyph;
        }
        Button ColorChoice(string label,string key,Entry entry,int width){
            var item=new StudioButton{Width=width,Height=26,Margin=new Padding(0,0,0,1),Text=label,AccessibleName=label,Paints=paint,Swatch=BadgeColor(key),SwatchSelected=entry.TagColor==key};
            item.Click+=delegate{colorsMenu.Close();if(IsHandleCreated)BeginInvoke(new Action(()=>ChangeTag(entry,key)));};return item;
        }
        void ShowTagColors(Entry entry,Point position){
            if(entry==null)return;EndNote(false);colorsMenu.Close();while(colorsMenu.Items.Count>0){var item=colorsMenu.Items[0];colorsMenu.Items.RemoveAt(0);item.Dispose();}
            colorsMenu.Renderer=new RowMenuRenderer(paint);colorsMenu.Padding=new Padding(6);colorsMenu.ShowImageMargin=false;colorsMenu.ShowCheckMargin=false;
            var body=new TableLayoutPanel{Width=264,Height=252,ColumnCount=2,RowCount=9,BackColor=paint.Head,ForeColor=paint.Text,Margin=Padding.Empty};
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,132));body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,132));
            var reset=ColorChoice("默认颜色",null,entry,262);body.Controls.Add(reset,0,0);body.SetColumnSpan(reset,2);
            for(int j=0;j<2;j++){
                body.Controls.Add(new Label{Text=j==0?"浅色系":"暗色系",ForeColor=paint.Muted,AutoSize=true,Margin=new Padding(5,4,0,3)},j,1);
                for(int i=0;i<7;i++){int n=j*7+i;body.Controls.Add(ColorChoice(TagNames[n],Config.TagColors[n],entry,130),j,i+2);}
            }
            colorsMenu.Items.Add(new ToolStripControlHost(body){AutoSize=false,Size=body.Size,Margin=Padding.Empty,Padding=Padding.Empty});colorsMenu.Show(grid,position);
        }
        void ChangeTag(Entry entry,string key){
            int i=liveLegacy.IndexOf(entry);if(i<0)return;
            try{
                ApplyLegacy(Config.SaveTagColor(legacyPath,legacyRevision,i,key));ReloadGrid(liveLegacy[i]);
            }catch(InvalidDataException ex){Error(ex.Message);}catch(IOException){Error("无法保存标签颜色，请检查配置是否被占用。");}catch(UnauthorizedAccessException){Error("配置目录不可写。");}
        }
        sealed class RowMove {internal readonly int Index;internal readonly byte[] Revision;internal RowMove(int index,byte[] revision){Index=index;Revision=revision;}}
        void DragTarget(object sender,DragEventArgs e){
            if(activeDrag==null||!e.Data.GetDataPresent(MoveFormat,false)||!ReferenceEquals(activeDrag.Revision,legacyRevision)){
                e.Effect=DragDropEffects.None;dragScroll.Stop();SetDrop(-1);return;
            }
            dragPointer=grid.PointToClient(new Point(e.X,e.Y));int insert=DropInsertion(dragPointer);
            e.Effect=insert<0?DragDropEffects.None:DragDropEffects.Move;SetDrop(insert);
            if(insert>=0&&DragScrollDirection(dragPointer)!=0)dragScroll.Start();else dragScroll.Stop();
        }
        void AdvanceDragScroll(){
            if(activeDrag==null){dragScroll.Stop();return;}
            int step=DragScrollDirection(dragPointer);
            if(step==0){dragScroll.Stop();return;}
            grid.SetScrollPosition(grid.ScrollPosition+step);SetDrop(DropInsertion(dragPointer));
        }
        int DragScrollDirection(Point point){
            const int edge=25;
            if(point.Y<grid.ColumnHeadersHeight+edge&&grid.ScrollPosition>0)return -1;
            if(point.Y>=grid.ClientSize.Height-edge&&grid.ScrollPosition<grid.ScrollEnd)return 1;
            return 0;
        }
        void DropRow(object sender,DragEventArgs e){
            dragScroll.Stop();int line=DropInsertion(grid.PointToClient(new Point(e.X,e.Y)));SetDrop(-1);
            var row=activeDrag;
            if(row!=null&&e.Data.GetDataPresent(MoveFormat,false)&&ReferenceEquals(row.Revision,legacyRevision)&&line>=0)MoveRow(row.Index,line>row.Index?line-1:line);
        }
        int DropInsertion(Point p){
            if(search.Text.Trim().Length>0||grid.RowCount==0||p.X< -2||p.X>grid.Width+16||p.Y<0||p.Y>=grid.Height+2)return -1;
            int first=grid.ScrollPosition;
            if(p.Y<grid.ColumnHeadersHeight)return first;
            int tail=first;
            for(int row=first;row<grid.RowCount;row++){
                var area=grid.GetRowDisplayRectangle(row,false);if(area.Height<=0||area.Top>=grid.ClientSize.Height)break;
                if(p.Y<area.Top+area.Height/2)return row;
                tail=row+1;
                if(p.Y<area.Bottom)return tail;
            }
            return tail;
        }
        void MoveToEdge(bool top){
            if(search.Text.Trim().Length>0){tip.Text="清空搜索后可以调整服务器顺序。";return;}
            int index=liveLegacy.IndexOf(Current);if(index>=0)MoveRow(index,top?0:liveLegacy.Count-1);
        }
        void SetDrop(int index){if(dropMark==index)return;dropMark=index;grid.Invalidate();}
        void MoveSelected(int direction){if(search.Text.Trim().Length>0){tip.Text="清空搜索后可以调整服务器顺序。";return;}int i=liveLegacy.IndexOf(Current);if(i>=0)MoveRow(i,i+direction);}
        void MoveRow(int from,int to){
            if(from==to||from<0||to<0||from>=liveLegacy.Count||to>=liveLegacy.Count)return;
            try{ApplyLegacy(Config.MoveLegacy(legacyPath,legacyRevision,from,to));ReloadGrid(liveLegacy[to]);tip.Text="服务器顺序已保存";}
            catch(InvalidDataException ex){Error(ex.Message);}catch(IOException){Error("无法保存顺序，请检查 dhacker.ini 是否被占用。");}catch(UnauthorizedAccessException){Error("配置目录不可写。");}
        }
        Entry editingNote;
        void BeginNote(Entry entry){
            if(entry==null)return;EndNote(false);editingNote=entry;
            var input=new InlineNoteBox{Text=entry.Notes,MaxLength=300,BorderStyle=BorderStyle.FixedSingle,BackColor=paint.Head,ForeColor=paint.Text,Font=grid.Font,AccessibleName="行内修改备注"};
            noteEditor=input;grid.Controls.Add(input);PlaceNote();if(noteEditor==null)return;
            input.Finish=delegate(bool save){EndNote(save);grid.Focus();};
            input.LostFocus+=delegate{if(ReferenceEquals(noteEditor,input))EndNote(false);};input.BringToFront();input.Focus();input.SelectAll();tip.Text="回车保存备注 · Esc 取消";
        }
        void PlaceNote(){
            var row=grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r=>ReferenceEquals(r.Tag,editingNote));if(row==null){EndNote(false);return;}
            var cell=grid.GetCellDisplayRectangle(1,row.Index,true);if(cell.Height<18){EndNote(false);return;}
            noteEditor.SetBounds(cell.Left+4,cell.Top+(cell.Height-noteEditor.PreferredHeight)/2,Math.Max(1,cell.Width-8),noteEditor.PreferredHeight);
        }
        void EndNote(bool save){
            if(noteEditor==null)return;var input=noteEditor;var entry=editingNote;var note=input.Text;noteEditor=null;editingNote=null;grid.Controls.Remove(input);input.Dispose();
            tip.Text=ServerCount();
            if(!save||note==entry.Notes)return;
            int i=liveLegacy.IndexOf(entry);if(i<0)return;
            try{ApplyLegacy(Config.SaveLegacyNote(legacyPath,legacyRevision,i,note));ReloadGrid(liveLegacy[i]);tip.Text="备注已保存";}
            catch(InvalidDataException ex){Error(ex.Message);}catch(IOException){Error("无法保存备注，请检查 dhacker.ini 是否被占用。");}catch(UnauthorizedAccessException){Error("配置目录不可写。");}
        }
        Entry Current { get {return grid.CurrentRow==null?null:grid.CurrentRow.Tag as Entry;} }
        void ReloadGrid(Entry select) {
            EndNote(false);
            changing=true; try {
                var entries=AllEntries.ToList();var q=search.Text.Trim();
                var filtered=entries.Where(e=>q.Length==0||new[]{e.Address,e.User,e.Notes}.Any(x=>x.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0)).ToList();
                grid.Rows.Clear();int wanted=-1;
                var numbers=entries.Select((e,i)=>new{e,i}).ToDictionary(x=>x.e,x=>x.i+1);foreach(var e in filtered) {int i=grid.Rows.Add(numbers[e],e.Notes.Length==0?"—":e.Notes,e.Address,e.User);grid.Rows[i].Tag=e;if(e==select)wanted=i;}
                grid.ClearSelection();if(grid.Rows.Count>0){var row=grid.Rows[wanted>=0?wanted:0];grid.CurrentCell=row.Cells[0];row.Selected=true;}
                tip.Text=ServerCount();
            } finally {changing=false;} UpdateSelection();
        }
        void UpdateSelection() {
            var x=Current;if(!ReferenceEquals(lastSelected,x)){lastSelected=x;if(noteEditor==null)tip.Text=ServerCount();}connect.Enabled=x!=null;edit.Enabled=remove.Enabled=x!=null;cmEdit.Enabled=cmRemove.Enabled=edit.Enabled;
            selection.Text=x==null?"没有选中服务器":Short("已选："+(x.Notes.Length==0?"":x.Notes+" · ")+x.Address,54);
        }
        static string Short(string value,int max){return value.Length<=max?value:value.Substring(0,max-1)+"…";}
        void Error(string text){MessageBox.Show(this,text,"远程连接",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        Form Dialog(string title,int width,int height) {return new Form { Text=title,ClientSize=new Size(width,height),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,Font=Font };}
        void ToggleTheme(){
            var current=Current;int index=liveLegacy.IndexOf(current);
            try{
                ApplyLegacy(Config.SaveLegacyTheme(legacyPath,legacyRevision,!settings.Dark));
                ReloadGrid(index>=0&&index<liveLegacy.Count?liveLegacy[index]:null);
            }catch(InvalidDataException ex){Error(ex.Message);}
            catch(IOException){Error("无法保存主题，请检查 dhacker.ini 是否被占用。");}
            catch(UnauthorizedAccessException){Error("配置目录不可写，无法保存主题。");}
        }
        void ApplyLegacy(ImportResult result){
            bool themeChanged=settings.Dark!=result.DarkTheme;settings.Dark=result.DarkTheme;
            if(themeChanged&&paint!=null)SetTheme();
            liveLegacy=result.Entries;legacyLoaded=true;legacyRevision=result.Revision;
            var f=new FileInfo(legacyPath);legacyStamp=f.LastWriteTimeUtc;legacyLength=f.Exists?f.Length:0;
        }
        void MonitorLegacy(){
            if(colorsMenu.Visible||!Enabled||!Visible||noteEditor!=null||activeDrag!=null||OwnedForms.Any(f=>f.Modal))return;
            try{
                var f=new FileInfo(legacyPath);
                if(!f.Exists){if(!legacyLoaded)return;liveLegacy=new List<Entry>();legacyRevision=null;legacyLoaded=false;if(!settings.Dark){settings.Dark=true;SetTheme();}}
                else{if(legacyLoaded&&f.LastWriteTimeUtc==legacyStamp&&f.Length==legacyLength)return;ApplyLegacy(Config.ReadLegacy(legacyPath));}
                ReloadGrid(null);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        string GetStoredPassword(Entry entry){
            int index=liveLegacy.IndexOf(entry);if(index<0)throw new InvalidDataException("记录已更新，请刷新后再查看密码。");
            bool admin;return Config.ReadLegacyPassword(legacyPath,index,entry,out admin);
        }
        Form BuildEditor(Entry old,string previous){
            bool adding=old==null;
            var d=Dialog(adding?"新增服务器":"编辑服务器",560,448);
            d.FormBorderStyle=FormBorderStyle.None;
            var root=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=Padding.Empty,Padding=new Padding(1)};
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,59));root.RowStyles.Add(new RowStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.Absolute,60));
            var title=Label(d.Text,false);title.Font=new Font(Font,FontStyle.Bold);
            var picture=new PictureBox{Size=new Size(22,22),Image=Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom,Margin=new Padding(1,5,7,0)};
            var close=Caption("×","关闭");close.CaptionButton=false;close.DialogResult=DialogResult.Cancel;
            var head=Pair(Flow(false,picture,title),Flow(true,close));head.Tag="head";head.Padding=new Padding(20,0,20,0);
            var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=5,Padding=new Padding(20,15,20,14),Margin=Padding.Empty};
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,112));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute,33));for(int i=0;i<4;i++)body.RowStyles.Add(new RowStyle(SizeType.Percent,25));
            var intro=Label(adding?"填写连接信息，添加到服务器列表。":"修改当前服务器的连接信息。",true);intro.Margin=new Padding(0,3,0,0);body.Controls.Add(intro,0,0);body.SetColumnSpan(intro,2);
            string[] labels={"备注","服务器地址","端口","账号","密码"};int[] lengths={300,255,5,128,Math.Max(256,previous.Length)};
            string[] values=adding?new[]{"","","3389","administrator",""}:new[]{old.Notes,old.Host,old.Port.ToString(),old.User,previous};
            string[] cues={"例如：办公室电脑","例如：192.0.2.21","3389","输入远程登录账号","输入密码（可留空）"};
            int[] rows={1,2,2,3,4};var fields=new TextBox[labels.Length];
            for(int i=0;i<labels.Length;i++){
                var field=new TextBox{Text=values[i],MaxLength=lengths[i],AccessibleName=labels[i]};fields[i]=field;string cue=cues[i];
                field.HandleCreated+=delegate{SendMessage(field.Handle,0x1501,IntPtr.Zero,cue);};
                var shell=new StudioSearch(field){Dock=DockStyle.Top,FieldStyle=true,Margin=Padding.Empty};
                var label=Label(labels[i],false);label.Dock=DockStyle.Fill;label.Margin=new Padding(0,0,0,4);
                var slot=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=i==1?new Padding(0,0,12,0):Padding.Empty};
                slot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));slot.RowStyles.Add(new RowStyle(SizeType.Absolute,20));slot.RowStyles.Add(new RowStyle(SizeType.Percent,100));
                slot.Controls.Add(label,0,0);slot.Controls.Add(shell,0,1);body.Controls.Add(slot,i==2?1:0,rows[i]);if(i==0||i>=3)body.SetColumnSpan(slot,2);
            }
            values[4]="";
            var hint=Label(adding?"保存到同目录的 dhacker.ini。":"清空密码栏并保存可删除原密码。",true);
            var ok=ActionButton("保存",70,true);var cancel=ActionButton("取消",70);cancel.DialogResult=DialogResult.Cancel;
            var foot=Pair(Flow(false,hint),Flow(true,ok,cancel));foot.Tag="head";foot.Padding=new Padding(20,0,20,0);
            root.Controls.Add(head,0,0);root.Controls.Add(body,0,1);root.Controls.Add(foot,0,2);d.Controls.Add(root);d.AcceptButton=ok;d.CancelButton=cancel;
            head.Paint+=delegate(object sender,PaintEventArgs e){using(var pen=new Pen(paint.Line))e.Graphics.DrawLine(pen,0,head.Height-1,head.Width,head.Height-1);};
            foot.Paint+=delegate(object sender,PaintEventArgs e){using(var pen=new Pen(paint.Line))e.Graphics.DrawLine(pen,0,0,foot.Width,0);};
            root.Paint+=delegate(object sender,PaintEventArgs e){using(var pen=new Pen(paint.Line))e.Graphics.DrawRectangle(pen,0,0,root.Width-1,root.Height-1);};
            d.FormClosed+=delegate{fields[4].Clear();previous="";};
            paint.Apply(d);
                ok.Click+=delegate {
                    try {
                        int port;if(!int.TryParse(fields[2].Text.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out port))throw new InvalidDataException("请输入 1–65535 之间的端口。");
                        var entry=Config.Normalize(new Entry{Notes=fields[0].Text,Host=fields[1].Text,Port=port,User=fields[3].Text,List=Config.LegacyList},Config.LegacyList);
                        string password=fields[4].Text;
                        bool unchanged=old!=null&&string.Equals(password,previous,StringComparison.Ordinal);
                        if(unchanged&&password.Length>0&&Endpoint(old)!=Endpoint(entry)){
                            if(MessageBox.Show(d,"连接地址、端口或账号已变更。确认将原密码用于修改后的连接？","确认更改连接",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
                        }
                        int index=old==null?-1:liveLegacy.IndexOf(old);
                        if(old!=null&&index<0)throw new InvalidDataException("记录已更新，请刷新后再编辑。");
                        ApplyLegacy(Config.SaveLegacy(legacyPath,legacyRevision,index,entry,unchanged?null:password,null));
                        changing=true;search.Clear();changing=false;ReloadGrid(liveLegacy.FirstOrDefault(x=>Endpoint(x)==Endpoint(entry)&&x.Notes==entry.Notes));d.DialogResult=DialogResult.OK;
                    }catch(InvalidDataException ex){MessageBox.Show(d,ex.Message,"检查资料",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                    catch(IOException){MessageBox.Show(d,"无法保存 dhacker.ini，请检查文件或关闭正在使用它的旧版。","远程连接",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                    catch(UnauthorizedAccessException){MessageBox.Show(d,"配置目录不可写。","远程连接",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                };
            return d;
        }
        void Edit(Entry old){
            string previous="";
            if(old!=null){
                try{previous=GetStoredPassword(old)??"";}
                catch(InvalidDataException ex){Error(ex.Message);return;}
                catch(IOException){Error("无法读取 dhacker.ini，请刷新后重试。");return;}
                catch(UnauthorizedAccessException){Error("当前无权读取 dhacker.ini。");return;}
            }
            using(var d=BuildEditor(old,previous))d.ShowDialog(this);
        }
        Form StudioDialog(string title,int width,int height,Control body,string hint,string action,bool danger){
            var d=Dialog(title,width,height);d.FormBorderStyle=FormBorderStyle.None;
            var root=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(1)};
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.Absolute,55));root.RowStyles.Add(new RowStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.Absolute,55));
            var logo=new PictureBox{Image=Icon.ToBitmap(),Size=new Size(20,20),SizeMode=PictureBoxSizeMode.Zoom,Margin=new Padding(0,4,6,0)};
            var name=Label(title,false);name.Font=new Font(Font,FontStyle.Bold);
            var close=Caption("×","关闭");close.CaptionButton=false;close.DialogResult=DialogResult.Cancel;
            var header=Pair(Flow(false,logo,name),Flow(true,close));header.Tag="head";header.Padding=new Padding(17,0,17,0);
            header.Paint+=delegate(object sender,PaintEventArgs e){using(var pen=new Pen(paint.Line))e.Graphics.DrawLine(pen,0,header.Height-1,header.Width,header.Height-1);};
            var ok=ActionButton(action,action.Length>4?111:82,true);if(danger)ok.Tag="danger";ok.DialogResult=DialogResult.OK;
            var cancel=ActionButton("取消",64);cancel.DialogResult=DialogResult.Cancel;
            var footer=Pair(Flow(false,Label(hint,true)),Flow(true,ok,cancel));footer.ColumnStyles[0].Width=57;footer.ColumnStyles[1].Width=43;footer.Tag="head";footer.Padding=new Padding(14,0,14,0);
            footer.Paint+=delegate(object sender,PaintEventArgs e){using(var pen=new Pen(paint.Line))e.Graphics.DrawLine(pen,0,0,footer.Width,0);};
            body.Dock=DockStyle.Fill;body.Margin=new Padding(17,15,17,10);root.Controls.Add(header,0,0);root.Controls.Add(body,0,1);root.Controls.Add(footer,0,2);d.Controls.Add(root);d.CancelButton=cancel;d.AcceptButton=danger?cancel:ok;d.Shown+=delegate{cancel.Focus();};
            root.Paint+=delegate(object sender,PaintEventArgs e){using(var pen=new Pen(paint.Line))e.Graphics.DrawRectangle(pen,0,0,root.Width-1,root.Height-1);};paint.Apply(d);return d;
        }
        Control ServerSummary(Entry entry,string modes,string warning){
            var stack=new TableLayoutPanel{ColumnCount=1,RowCount=3};stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));stack.RowStyles.Add(new RowStyle(SizeType.Absolute,56));stack.RowStyles.Add(new RowStyle(SizeType.Absolute,modes==null?0:32));stack.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var title=new StudioSurface{Header=true,Tag="head",Dock=DockStyle.Fill,Margin=new Padding(0,0,0,4)};
            var iconTile=new StudioSurface{Width=27,Height=27,Location=new Point(10,12),Tag="selected"};
            var mark=new PictureBox{Image=MenuIcon("screen",paint.Accent),Size=new Size(23,23),Location=new Point(2,2),SizeMode=PictureBoxSizeMode.CenterImage};iconTile.Controls.Add(mark);title.Controls.Add(iconTile);
            var note=Label(entry.Notes.Length==0?"未填写备注":Short(entry.Notes,32),false);note.Font=new Font(Font,FontStyle.Bold);note.Location=new Point(46,7);
            var endpoint=Label(Short(entry.Address+" · "+entry.User,56),true);endpoint.Location=new Point(46,28);title.Controls.Add(note);title.Controls.Add(endpoint);stack.Controls.Add(title,0,0);
            if(modes!=null){var badges=Flow(false,modes.Split(new[]{"　·　"},StringSplitOptions.RemoveEmptyEntries).Select(Badge).ToArray());stack.Controls.Add(badges,0,1);}
            var notice=new StudioSurface{Dock=DockStyle.Top,Height=32,Margin=new Padding(0,1,0,0),Padding=new Padding(7,1,7,1)};
            var text=new Label{Text=warning,Dock=DockStyle.Fill,Tag="muted",TextAlign=ContentAlignment.MiddleLeft};notice.Controls.Add(text);stack.Controls.Add(notice,0,2);return stack;
        }
        Control Badge(string text){var label=new Label{Text=text,AutoSize=true,Location=new Point(5,4)};var b=new StudioSurface{Header=true,Tag="head",Width=TextRenderer.MeasureText(text,Font).Width+10,Height=23,Margin=new Padding(0,0,5,0)};b.Controls.Add(label);return b;}
        void Remove(){
            var x=Current;if(x==null)return;int index=liveLegacy.IndexOf(x);if(index<0)return;
            using(var d=StudioDialog("移除服务器",465,218,ServerSummary(x,null,"只移除共用配置里的记录，不会修改远程服务器本身。"),"使用同一份旧配置的程序也会受影响","移除",true))if(d.ShowDialog(this)!=DialogResult.OK)return;
            try{ApplyLegacy(Config.SaveLegacy(legacyPath,legacyRevision,index,null,null,null));ReloadGrid(null);}
            catch(InvalidDataException ex){Error(ex.Message);}catch(IOException){Error("无法保存 dhacker.ini，请检查文件或关闭旧版。");}catch(UnauthorizedAccessException){Error("配置目录不可写。");}
        }
        static string Key(Entry x) {return Endpoint(x);}
        Form BuildImportPreview(IList<Entry> rows,int duplicates,int skipped,int defaultPorts){
            var layout=new TableLayoutPanel{RowCount=3,ColumnCount=1};layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,29));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,28));
            var count=Label(string.Format("待导入 {0} 条 · 忽略重复 {1} 条 · 无效 {2} 条",rows.Count,duplicates,skipped),false);count.Font=new Font(Font,FontStyle.Bold);layout.Controls.Add(count,0,0);
            var preview=CreateGrid(new[]{"备注","服务器地址","账号"},new float[]{35,41,24});foreach(var e in rows)preview.Rows.Add(e.Notes,e.Address,e.User);
            var surface=new StudioSurface{Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=new Padding(1)};preview.ScrollBars=ScrollBars.None;surface.Controls.Add(preview);surface.Controls.Add(new StudioScroll(preview));layout.Controls.Add(surface,0,1);
            layout.Controls.Add(Label(defaultPorts>0?"请核对记录。未填端口默认使用 3389。":"请核对下方记录后再确认。",true),0,2);
            var d=StudioDialog("核对导入结果",560,325,layout,"将追加到 dhacker.ini · 不导入密码","确认导入",false);paint.Grid(preview);return d;
        }
        void Import() {
            using(var f=new OpenFileDialog { Title="导入服务器配置",Filter="服务器配置 (*.ini;*.json;*.csv)|*.ini;*.json;*.csv|旧版配置 (*.ini)|*.ini|JSON 配置 (*.json)|*.json|CSV 配置 (*.csv)|*.csv", CheckFileExists=true, RestoreDirectory=true }) {
                string old=legacyPath;if(File.Exists(old))f.FileName=old;
                if(f.ShowDialog(this)!=DialogResult.OK)return;
                try {
                    ImportResult imported;switch(Path.GetExtension(f.FileName).ToLowerInvariant()){
                        case ".ini":
                            if(string.Equals(Path.GetFullPath(f.FileName),legacyPath,StringComparison.OrdinalIgnoreCase)){var refreshed=Config.ReadLegacy(legacyPath);ApplyLegacy(refreshed);settings.LastList=Config.LegacyList;search.Clear();ReloadGrid(null);return;}
                            imported=Config.ReadLegacy(f.FileName);if(legacyLoaded)foreach(var e in imported.Entries)e.List="INI 导入";break;
                        case ".json":imported=new ImportResult();imported.Entries.AddRange(Config.Load(f.FileName).Servers);break;
                        case ".csv":imported=Config.ReadCsv(f.FileName);break;
                        default:throw new InvalidDataException("只支持旧版 INI、JSON 或 CSV 文件。");
                    }
                    foreach(var e in imported.Entries.Where(e=>e.List==Config.LegacyList))e.List="默认列表";
                    var keys=new HashSet<string>(AllEntries.Select(Key),StringComparer.OrdinalIgnoreCase);var unique=imported.Entries.Where(e=>keys.Add(Key(e))).ToList();
                    if(unique.Count==0){Error("没有需要新增的服务器记录（可能已经全部导入）。");return;}
                    if(liveLegacy.Count+unique.Count>10000)throw new InvalidDataException("导入后超过 10000 条记录。");
                    using(var d=BuildImportPreview(unique,imported.Entries.Count-unique.Count,imported.Skipped,imported.DefaultPorts))if(d.ShowDialog(this)!=DialogResult.OK)return;
                    ApplyLegacy(Config.SaveLegacy(legacyPath,legacyRevision,-1,null,null,unique));changing=true;search.Clear();changing=false;ReloadGrid(null);
                } catch(InvalidDataException ex){Error(ex.Message);}catch{Error("无法读取此配置。请确认文件未损坏且可读。");}
            }
        }
        void Export() {
            var x=Current;using(var f=new SaveFileDialog { Title="导出服务器配置",Filter="JSON 完整备份 (*.json)|*.json|CSV 主机清单 (*.csv)|*.csv"+(x!=null?"|RDP 当前服务器 (*.rdp)|*.rdp":""),FileName="远程连接配置",OverwritePrompt=true,AddExtension=true,RestoreDirectory=true }){
                if(f.ShowDialog(this)!=DialogResult.OK)return;
                try {
                    string ext=Path.GetExtension(f.FileName).ToLowerInvariant();string expected=f.FilterIndex==1?".json":f.FilterIndex==2?".csv":".rdp";
                    if(ext!=expected)throw new InvalidDataException("文件扩展名必须与导出格式相符。");
                    if(string.Equals(Path.GetFullPath(f.FileName),legacyPath,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("请导出到其他路径，不要覆盖正在使用的配置。");
                    if(ext==".json")Config.Save(f.FileName,new Settings {Version=settings.Version,Dark=settings.Dark,LastList=settings.LastList,Servers=AllEntries.ToList()});else if(ext==".csv")Config.ExportCsv(f.FileName,AllEntries);else if(x!=null)Config.WriteRdp(f.FileName,x);
                    tip.Text="已导出配置 · 不包含密码";
                }catch(InvalidDataException ex){Error(ex.Message);}catch{Error("导出失败，请检查目标目录是否可写。");}
            }
        }
        void Connect() {
            var x=Current;if(x==null)return;
            try {
                string modes=(resolution.SelectedIndex==1?"小屏幕 · 800×600":"全屏幕")+(adminMode.Checked?"　·　强制登录模式":"")+(localDrives.Checked?"　·　共享本地磁盘":"　·　不共享本地磁盘");
                string warning=localDrives.Checked?"远程电脑可访问允许重定向的本地磁盘，请仅连接你信任的服务器。":"本次不会共享本地磁盘。";
                using(var d=StudioDialog("连接服务器",465,285,ServerSummary(x,modes,warning),"由 Windows 远程桌面打开","打开远程桌面",false))if(d.ShowDialog(this)!=DialogResult.OK)return;
                string password=GetStoredPassword(x);
                bool reused=NativeRdp.Open(x,password,adminMode.Checked,resolution.SelectedIndex==1,localDrives.Checked);
                if(!reused&&!string.IsNullOrEmpty(password))tip.Text="Windows 无法保护这次凭据，请在远程桌面窗口手动输入。";
            }catch(InvalidDataException ex){Error(ex.Message);}catch{Error("未能启动 Windows 远程桌面客户端。");}
        }
    }
}
