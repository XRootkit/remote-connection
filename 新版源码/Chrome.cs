using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace RemoteDesktopList {
    internal static class Chrome {
        internal static GraphicsPath Rounded(Rectangle r,int n){var p=new GraphicsPath();int d=n*2;p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
    }
    internal class StudioButton : Button {
        internal Palette Paints;
        bool hover,down;
        internal bool CaptionButton,SegmentSelected;
        internal string Glyph;
        internal Color? Swatch;internal bool SwatchSelected;
        internal StudioButton(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;down=false;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=e.Button==MouseButtons.Left;Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
        protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var p=Paints;if(p==null||Width<8||Height<8){base.OnPaint(e);return;}
            var g=e.Graphics;bool danger=Equals(Tag,"danger");bool primary=Equals(Tag,"primary")||danger;
            Color bg=CaptionButton?p.Head:primary&&Enabled?(danger?(hover?Color.FromArgb(184,60,78):Color.FromArgb(168,50,67)):(hover?Color.FromArgb(44,111,223):p.Blue)):p.Surface;
            if(Enabled&&!primary&&(hover||down))bg=Glyph=="close"?Color.FromArgb(242,170,182):Glyph=="min"?Color.FromArgb(168,222,192):Glyph=="max"||Glyph=="restore"?Color.FromArgb(224,181,68):p.Hover;
            if(SegmentSelected)bg=p.Select;
            Color fg=!Enabled?p.Muted:primary?Color.White:SegmentSelected?p.Accent:p.Text;
            if(Enabled&&(hover||down)&&Glyph!=null){if(Glyph=="close")fg=Color.FromArgb(88,32,44);else if(CaptionButton&&Glyph=="min")fg=Color.FromArgb(25,67,46);else if(CaptionButton&&(Glyph=="max"||Glyph=="restore"))fg=Color.FromArgb(36,25,0);}
            if(Swatch.HasValue){
                g.Clear(p.Head);g.SmoothingMode=SmoothingMode.AntiAlias;
                if(hover||Focused&&ShowFocusCues)using(var path=Chrome.Rounded(new Rectangle(1,1,Width-2,Height-2),4))using(var brush=new SolidBrush(p.Select))g.FillPath(brush,path);
                using(var brush=new SolidBrush(Swatch.Value))g.FillEllipse(brush,7,(Height-14)/2,14,14);
                TextRenderer.DrawText(g,Text,Font,new Rectangle(29,0,Width-49,Height),p.Text,TextFormatFlags.Left|TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter);
                if(SwatchSelected)TextRenderer.DrawText(g,"✓",Font,new Rectangle(Width-20,0,17,Height),p.Accent,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);return;
            }
            g.Clear(Parent==null?p.Surface:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Chrome.Rounded(new Rectangle(0,0,Width-1,Height-1),5))
            using(var fill=new SolidBrush(bg))
            using(var pen=new Pen(Focused&&ShowFocusCues?p.Accent:(primary&&Enabled?bg:p.Line))){g.FillPath(fill,path);if(!CaptionButton||hover||down||Focused&&ShowFocusCues)g.DrawPath(pen,path);}
            bool themeGlyph=Glyph=="sun"||Glyph=="moon";var textBounds=ClientRectangle;
            if(Glyph!=null){DrawGlyph(g,Glyph,fg,themeGlyph?16:Width/2,Height/2);if(!themeGlyph)return;textBounds=new Rectangle(25,0,Width-27,Height);}
            TextRenderer.DrawText(g,Text,Font,textBounds,fg,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
        }
        internal static void DrawGlyph(Graphics g,string name,Color color,int x,int y){
            using(var p=new Pen(color,1.25f))using(var fill=new SolidBrush(color)){
                p.StartCap=p.EndCap=LineCap.Round;
                if(name=="min")g.DrawLine(p,x-4,y+2,x+4,y+2);
                else if(name=="max"||name=="restore"){
                    if(name=="restore"){g.DrawLine(p,x-2,y-5,x+5,y-5);g.DrawLine(p,x+5,y-5,x+5,y+2);}
                    using(var outline=Chrome.Rounded(new Rectangle(x-4,y-4,8,8),1))g.DrawPath(p,outline);
                }else if(name=="close"){g.DrawLine(p,x-3,y-3,x+3,y+3);g.DrawLine(p,x+3,y-3,x-3,y+3);}
                else if(name=="sun"){
                    g.FillEllipse(fill,x-3.3f,y-3.3f,6.6f,6.6f);
                    for(int i=0;i<8;i++){double a=i*Math.PI/4;g.DrawLine(p,x+(float)Math.Cos(a)*4.9f,y+(float)Math.Sin(a)*4.9f,x+(float)Math.Cos(a)*6.5f,y+(float)Math.Sin(a)*6.5f);}
                }else if(name=="moon"){
                    using(var moon=new GraphicsPath()){moon.StartFigure();moon.AddBezier(x-1.0f,y-6.3f,x-8.4f,y-4.4f,x-7.6f,y+6.4f,x+0.3f,y+6.5f);moon.AddBezier(x+0.3f,y+6.5f,x+3.6f,y+6.6f,x+5.8f,y+4.6f,x+6.4f,y+1.7f);moon.AddBezier(x+6.4f,y+1.7f,x+1.1f,y+3.5f,x-2.7f,y-1.1f,x-1.0f,y-6.3f);moon.CloseFigure();g.FillPath(fill,moon);}
                }
            }
        }
    }
    internal sealed class InlineNoteBox : TextBox {
        internal Action<bool> Finish;
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
            var key=keyData&Keys.KeyCode;
            if(key==Keys.Enter||key==Keys.Escape){if(Finish!=null)Finish(key==Keys.Enter);return true;}
            return base.ProcessCmdKey(ref msg,keyData);
        }
    }
    internal sealed class StudioContextMenu : ContextMenuStrip {
        protected override void OnSizeChanged(EventArgs e){
            base.OnSizeChanged(e);if(Width<=16||Height<=16)return;
            using(var path=Chrome.Rounded(new Rectangle(0,0,Width,Height),7)){
                var previous=Region;Region=new Region(path);if(previous!=null)previous.Dispose();
            }
        }
    }
    internal sealed class StudioSurface : Panel {
        internal Palette Paints;
        internal bool Header;
        internal StudioSurface(){DoubleBuffered=true;}
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);var p=Paints;if(p==null||Width<8||Height<8)return;
            e.Graphics.Clear(Parent==null?p.Surface:Parent.BackColor);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Chrome.Rounded(new Rectangle(0,0,Width-1,Height-1),7))using(var fill=new SolidBrush(Equals(Tag,"selected")?p.Select:Header?p.Head:p.Surface))using(var pen=new Pen(p.Line)){
                e.Graphics.FillPath(fill,path);e.Graphics.DrawPath(pen,path);
            }
        }
    }
    internal sealed class StudioToggle : CheckBox {
        internal Palette Paints;
        internal StudioToggle(){AutoSize=false;Height=34;Width=104;Margin=new Padding(2,0,2,0);SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
        protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var p=Paints;if(p==null){base.OnPaint(e);return;}var g=e.Graphics;g.Clear(Parent==null?p.Head:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            int y=Height/2-8;
            using(var path=Chrome.Rounded(new Rectangle(1,y,28,16),8))using(var b=new SolidBrush(Checked?p.Blue:p.Line))g.FillPath(b,path);
            using(var b=new SolidBrush(Color.FromArgb(235,239,247)))g.FillEllipse(b,Checked?16:4,y+3,10,10);
            TextRenderer.DrawText(g,Text,Font,new Rectangle(34,0,Width-34,Height),p.Text,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
            if(Focused&&ShowFocusCues)using(var pen=new Pen(p.Accent))g.DrawRectangle(pen,0,2,Width-2,Height-5);
        }
    }
    internal sealed class ScreenChoice : Panel {
        internal Palette Paints;
        readonly StudioButton full,compact;
        int selectedIndex;
        internal ScreenChoice(){
            Width=169;Height=32;Margin=new Padding(3,0,5,0);DoubleBuffered=true;AccessibleName="分辨率";
            full=new StudioButton{Text="全屏幕",Width=49,Height=25,Location=new Point(3,3),AccessibleName="全屏幕"};
            compact=new StudioButton{Text="小屏幕 · 800×600",Width=111,Height=25,Location=new Point(54,3),AccessibleName="小屏幕 800×600"};
            full.Click+=delegate{SelectedIndex=0;};compact.Click+=delegate{SelectedIndex=1;};
            full.KeyDown+=ChooseKey;compact.KeyDown+=ChooseKey;Controls.Add(full);Controls.Add(compact);SelectedIndex=0;
        }
        void ChooseKey(object sender,KeyEventArgs e){if(e.KeyCode!=Keys.Left&&e.KeyCode!=Keys.Right)return;e.Handled=true;e.SuppressKeyPress=true;SelectedIndex=e.KeyCode==Keys.Left?0:1;(SelectedIndex==0?full:compact).Focus();}
        internal int SelectedIndex {
            get{return selectedIndex;}
            set{selectedIndex=value==1?1:0;full.SegmentSelected=selectedIndex==0;compact.SegmentSelected=selectedIndex==1;full.Invalidate();compact.Invalidate();}
        }
        protected override void OnPaint(PaintEventArgs e){
            var p=Paints;if(p==null)return;e.Graphics.Clear(Parent==null?p.Head:Parent.BackColor);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Chrome.Rounded(new Rectangle(0,0,Width-1,Height-1),6))using(var fill=new SolidBrush(p.Surface))using(var pen=new Pen(p.Line)){
                e.Graphics.FillPath(fill,path);e.Graphics.DrawPath(pen,path);
            }
        }
    }
    internal sealed class StudioSearch : Panel {
        internal Palette Paints;
        readonly TextBox input;
        internal bool FieldStyle;
        internal StudioSearch(TextBox textbox){
            input=textbox;Width=259;Height=34;Margin=new Padding(3,0,3,0);DoubleBuffered=true;
            input.BorderStyle=BorderStyle.None;Controls.Add(input);
            input.GotFocus+=delegate{Invalidate();};input.LostFocus+=delegate{Invalidate();};MouseDown+=delegate{input.Focus();};
        }
        protected override void OnLayout(LayoutEventArgs e){base.OnLayout(e);if(input!=null){input.Location=new Point(10,(Height-input.PreferredHeight)/2);input.Width=Math.Max(1,Width-20);}}
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);var p=Paints;if(p==null||Width<8||Height<8)return;
            e.Graphics.Clear(Parent==null?p.Surface:Parent.BackColor);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Chrome.Rounded(new Rectangle(0,0,Width-1,Height-1),5))using(var pen=new Pen(input.Focused?p.Accent:p.Line))using(var brush=new SolidBrush(FieldStyle?p.Head:p.Surface)){e.Graphics.FillPath(brush,path);e.Graphics.DrawPath(pen,path);}
        }
    }
    internal sealed class Choice : Button {
        internal readonly List<string> Items=new List<string>();internal Palette Paints;
        readonly ContextMenuStrip drop=new ContextMenuStrip {ShowImageMargin=false};
        int selected=-1;
        internal event EventHandler SelectedIndexChanged;
        internal Choice(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true); Height=34;Margin=new Padding(3,2,3,2);}
        internal int SelectedIndex {
            get{return selected;}
            set {int next=value>=0&&value<Items.Count?value:-1;if(next==selected)return;selected=next;Text=SelectedItem??"";Invalidate();if(SelectedIndexChanged!=null)SelectedIndexChanged(this,EventArgs.Empty);}
        }
        internal string SelectedItem {get{return selected>=0&&selected<Items.Count?Items[selected]:null;}set{SelectedIndex=-1;SelectedIndex=Items.IndexOf(value);}}
        protected override void OnClick(EventArgs e){
            base.OnClick(e);drop.Items.Clear();drop.MinimumSize=new Size(Width,0);
            if(Paints!=null){drop.BackColor=Paints.Surface;drop.ForeColor=Paints.Text;drop.Renderer=new ToolStripProfessionalRenderer(new ChoiceColors(Paints));}
            for(int i=0;i<Items.Count;i++){int index=i;var item=new ToolStripMenuItem(Items[i]){Checked=i==selected,ForeColor=drop.ForeColor};item.Click+=delegate{SelectedIndex=index;};drop.Items.Add(item);}
            if(drop.Items.Count>0)drop.Show(this,new Point(0,Height+2));
        }
        protected override void OnPaint(PaintEventArgs e){
            var p=Paints;if(p==null||Width<8||Height<8){base.OnPaint(e);return;}
            var g=e.Graphics;g.Clear(Parent==null?p.Surface:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Chrome.Rounded(new Rectangle(0,0,Width-1,Height-1),5))using(var brush=new SolidBrush(p.Surface))using(var pen=new Pen(Focused&&ShowFocusCues?p.Accent:p.Line)) {g.FillPath(brush,path);g.DrawPath(pen,path);}
            TextRenderer.DrawText(g,SelectedItem??"",Font,new Rectangle(8,0,Width-28,Height),p.Text,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            int y=Height/2;using(var pen=new Pen(p.Text,1.1F)){g.DrawLines(pen,new[]{new Point(Width-17,y-2),new Point(Width-13,y+2),new Point(Width-9,y-2)});}
        }
        protected override void Dispose(bool disposing){if(disposing)drop.Dispose();base.Dispose(disposing);}
        sealed class ChoiceColors:ProfessionalColorTable{
            readonly Palette p;internal ChoiceColors(Palette colors){p=colors;UseSystemColors=false;}
            public override Color ToolStripDropDownBackground{get{return p.Surface;}}
            public override Color MenuItemSelected{get{return p.Select;}}
            public override Color MenuItemBorder{get{return p.Line;}}
            public override Color MenuBorder{get{return p.Line;}}
            public override Color CheckBackground{get{return p.Select;}}
            public override Color CheckSelectedBackground{get{return p.Select;}}
            public override Color CheckPressedBackground{get{return p.Select;}}
        }
    }
    internal sealed class StudioGrid : DataGridView {
        internal StudioScroll ScrollControl;
        internal int PageRows {get{return Math.Max(1,(ClientSize.Height-ColumnHeadersHeight)/Math.Max(1,RowTemplate.Height));}}
        internal int ScrollEnd {get{return Math.Max(0,Rows.Count-PageRows);}}
        internal int ScrollPosition {get{return Math.Max(0,FirstDisplayedScrollingRowIndex);}}
        internal void SetScrollPosition(int index){
            if(Rows.Count==0)return;
            int target=Math.Max(0,Math.Min(ScrollEnd,index));if(ScrollPosition!=target)FirstDisplayedScrollingRowIndex=target;
        }
        protected override void OnMouseWheel(MouseEventArgs e){
            if(ScrollControl==null){base.OnMouseWheel(e);return;}
            int lines=SystemInformation.MouseWheelScrollLines;if(lines==0)return;if(lines<0)lines=PageRows;
            int ticks=e.Delta/120;if(ticks==0)ticks=Math.Sign(e.Delta);SetScrollPosition(ScrollPosition-ticks*lines);
        }
    }
    internal sealed class StudioScroll : Control {
        internal Palette Paints;
        readonly StudioGrid grid;
        bool drag,hover;
        int dragOffset;
        internal StudioScroll(StudioGrid value){
            grid=value;grid.ScrollControl=this;Dock=DockStyle.Right;Width=13;TabStop=false;AccessibleName="服务器列表滚动条";
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
            grid.Scroll+=delegate{Invalidate();};grid.RowsAdded+=delegate{Sync();};grid.RowsRemoved+=delegate{Sync();};grid.SizeChanged+=delegate{Sync();};Sync();
        }
        void Sync(){if(IsDisposed)return;Visible=grid.ScrollEnd>0;Invalidate();}
        Rectangle Lane {get{int top=grid.ColumnHeadersHeight+5;return new Rectangle(3,top,Width-6,Math.Max(0,Height-top-5));}}
        Rectangle Thumb {
            get{
                Rectangle lane=Lane;if(lane.Height<1)return Rectangle.Empty;
                int h=Math.Min(lane.Height,Math.Max(24,(int)Math.Round((double)lane.Height*grid.PageRows/Math.Max(1,grid.Rows.Count))));
                int travel=lane.Height-h;int y=lane.Top+(grid.ScrollEnd==0?0:(int)Math.Round((double)travel*Math.Min(grid.ScrollPosition,grid.ScrollEnd)/grid.ScrollEnd));
                return new Rectangle(lane.Left,y,lane.Width,h);
            }
        }
        protected override void OnPaint(PaintEventArgs e){
            if(Paints==null)return;var p=Paints;e.Graphics.Clear(p.Canvas);
            using(var brush=new SolidBrush(p.Head))e.Graphics.FillRectangle(brush,0,0,Width,grid.ColumnHeadersHeight);
            Rectangle thumb=Thumb;if(thumb.Width<5||thumb.Height<6)return;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Chrome.Rounded(thumb,3))using(var brush=new SolidBrush(drag||hover?p.Muted:p.Line))e.Graphics.FillPath(brush,path);
        }
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;var thumb=Thumb;if(thumb.IsEmpty)return;
            if(thumb.Contains(e.Location)){drag=true;dragOffset=e.Y-thumb.Top;Capture=true;Invalidate();}
            else if(e.Y>=Lane.Top&&e.Y<Lane.Bottom)grid.SetScrollPosition(grid.ScrollPosition+(e.Y<thumb.Top?-grid.PageRows:grid.PageRows));
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);if(drag){var lane=Lane;int travel=lane.Height-Thumb.Height;if(travel>0)grid.SetScrollPosition((int)Math.Round((double)(e.Y-dragOffset-lane.Top)*grid.ScrollEnd/travel));}
            bool now=Thumb.Contains(e.Location);if(now!=hover){hover=now;Invalidate();}
        }
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(drag){drag=false;Capture=false;Invalidate();}}
        protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture&&drag){drag=false;Invalidate();}}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
    }
}
