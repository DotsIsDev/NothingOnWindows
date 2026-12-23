using System.Text.Json;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NothingOnWindows.Core;
using NothingOnWindows.UI;

namespace NothingOnWindows;

public partial class MainWindow
{
    internal async Task RunUiSmokeAsync(string reportPath)
    {
        var checks=new List<string>();
        void Check(bool ok,string name){if(!ok)throw new InvalidOperationException(name);checks.Add(name);}
        async Task Idle()=>await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        T Find<T>(DependencyObject root,string? name=null) where T:DependencyObject
        {
            if(root is T found&&(name==null||root is FrameworkElement element&&element.Name==name))return found;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            {try{return Find<T>(VisualTreeHelper.GetChild(root,i),name);}catch(KeyNotFoundException){}}
            throw new KeyNotFoundException(typeof(T).Name);
        }
        Check(Width<=440&&Height<=800&&MinWidth==330&&Math.Abs(Width/Height-.55)<.001,"Compact portrait defaults");
        Check(Icon!=null&&Icon.Width>0,"Pixel headphone icon loaded");
        SetConnectionIndicator(true);Check(ConnectionBadge.Text=="Connected"&&ConnectionDot.Fill is SolidColorBrush green&&green.Color.G>green.Color.R&&green.Color.G>green.Color.B,"Connected status has green dot");
        SetConnectionIndicator(false);Check(ConnectionBadge.Text=="Offline"&&ConnectionDot.Effect==null,"Offline status remains neutral");
        Check(WindowStyle==WindowStyle.None,"Native title bar removed");
        Check(System.Windows.Shell.WindowChrome.GetWindowChrome(this)!=null,"Native window drag and resize chrome present");
        var hwnd=new WindowInteropHelper(this).Handle;
        var dpi=VisualTreeHelper.GetDpi(this);
        NativeSmoke.SendMessage(hwnd,0x0231,IntPtr.Zero,IntPtr.Zero);
        for(int edge=1;edge<=8;edge++)
        {
            IntPtr bounds=Marshal.AllocHGlobal(Marshal.SizeOf<NativeSmoke.Rect>());
            try
            {
                Marshal.StructureToPtr(new NativeSmoke.Rect{Left=100,Top=80,Right=100+(int)(385*dpi.DpiScaleX),Bottom=80+(int)(700*dpi.DpiScaleY)},bounds,false);
                NativeSmoke.SendMessage(hwnd,0x0214,new IntPtr(edge),bounds);
                var result=Marshal.PtrToStructure<NativeSmoke.Rect>(bounds);
                Check(Math.Abs((result.Right-result.Left)/(double)(result.Bottom-result.Top)-.55*dpi.DpiScaleX/dpi.DpiScaleY)<.002,"Native resize hook preserves ratio: edge "+edge);
            }
            finally{Marshal.FreeHGlobal(bounds);}
        }
        NativeSmoke.SendMessage(hwnd,0x0232,IntPtr.Zero,IntPtr.Zero);
        NativeSmoke.SendMessage(hwnd,0x0112,new IntPtr(0xf030),IntPtr.Zero);await Idle();
        Check(WindowState==WindowState.Normal,"Maximize cannot break portrait ratio");
        string instanceName="NothingOnWindows.Test."+Guid.NewGuid().ToString("N");
        using(var primary=new SingleInstanceSession(instanceName))
        using(var secondary=new SingleInstanceSession(instanceName))
        {
            Check(primary.IsPrimary&&!secondary.IsPrimary,"Duplicate launch recognizes existing instance");
            var signaled=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);primary.Listen(()=>signaled.TrySetResult());
            Check(secondary.SignalPrimary(),"Duplicate launch can signal primary");
            await signaled.Task.WaitAsync(TimeSpan.FromSeconds(3));Check(true,"Activation reaches primary instance");
        }
        var hashes=new HashSet<string>();
        foreach(byte preset in new byte[]{0,3,2,1})
        {
            client.State.Preset=preset;client.State.Advanced=false;PreviewPage("Equalizer");await Idle();
            var dial=Find<SimpleEqDial>(PageContent);
            var bitmap=new RenderTargetBitmap((int)dial.ActualWidth,(int)dial.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(dial);
            var pixels=new byte[bitmap.PixelWidth*bitmap.PixelHeight*4];bitmap.CopyPixels(pixels,bitmap.PixelWidth*4,0);
            hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels)));
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using(var imageFile=File.Create(reportPath+".preset-"+preset+".png"))encoder.Save(imageFile);
        }
        Check(hashes.Count==4,"All four preset graphs render differently");
        IEnumerable<T> All<T>(DependencyObject root) where T:DependencyObject
        {
            if(root is T match)yield return match;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                foreach(var child in All<T>(VisualTreeHelper.GetChild(root,i)))yield return child;
        }
        Button Choice(string text)=>All<Button>(PageContent).First(b=>b.Content is string label&&label==text);
        bool ModeSelected(string label)=>All<Button>(PageContent).Any(b=>System.Windows.Automation.AutomationProperties.GetName(b)==label+", selected");
        void Receive(ushort command,byte[] bytes)
        {foreach(var frame in new FrameParser().Push(Protocol.Encode(command,17,bytes)))client.ProcessFrame(frame);}
        async Task Updated(){await Task.Delay(200);await Idle();}
        Check(poll.Interval<=TimeSpan.FromSeconds(2),"Fast read-only setting synchronization enabled");
        PreviewPage("Sound");Receive(0x401e,[1,4,0,2,4,0]);await Updated();
        Check(ModeSelected("Noise cancellation"),"Device read selects current ANC mode");
        Receive(0xe003,[1,7]);await Updated();
        Check(ModeSelected("Transparency")&&!ModeSelected("Noise cancellation"),"Physical ANC push updates visible Sound controls");
        Receive(0x6003,[1,5]);await Updated();Check(ModeSelected("Off"),"Alternate ANC push updates Off selection");
        Receive(0x401e,[1,1,0,2,1,0]);await Updated();
        Check(ModeSelected("Noise cancellation")&&Choice("High").Background==lime,"Fallback query updates both ANC mode and strength");
        Receive(0x404f,[2,0]);await Updated();Check(ModeSelected("Concert mode"),"External spatial audio change updates Concert selection");
        Receive(0x404f,[3,0]);await Updated();Check(ModeSelected("Cinema mode")&&!ModeSelected("Concert mode"),"External spatial audio change updates Cinema selection");
        Receive(0x404e,[1,5]);await Updated();Check(Choice("Level 1").Background==lime,"External bass setting updates level one selection");
        Receive(0x404e,[1,10]);await Updated();Check(Choice("Level 2").Background==lime&&Choice("Level 1").Background!=lime,"External bass setting replaces previous selection");
        Receive(0x4041,[1]);await Updated();Check(All<ToggleButton>(PageContent).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Low lag mode").IsChecked==true,"External low lag change turns toggle on");
        Receive(0x4041,[2]);await Updated();Check(All<ToggleButton>(PageContent).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Low lag mode").IsChecked==false,"External low lag change turns toggle off");
        var soundCard=PageContent.Children[0];Receive(0x401e,[1,1,0,2,1,0]);await Updated();
        Check(ReferenceEquals(soundCard,PageContent.Children[0]),"Unchanged polling result does not recreate Sound controls");
        Receive(0x4007,[1,6,80]);await Updated();soundCard=PageContent.Children[0];
        Receive(0xe001,[1,6,79]);await Updated();Check(ReferenceEquals(soundCard,PageContent.Children[0]),"Battery update leaves sound controls intact");
        PreviewPage("Equalizer");Receive(0x404c,[0]);Receive(0x401f,[0]);await Updated();
        var oldGraph=Find<SimpleEqDial>(PageContent);Receive(0x401f,[3]);await Updated();
        Check(Choice("More bass").Background==lime&&!ReferenceEquals(oldGraph,Find<SimpleEqDial>(PageContent)),"Device EQ preset updates selection and graph on open EQ tab");
        oldGraph=Find<SimpleEqDial>(PageContent);Receive(0xe003,[1,7]);await Updated();
        Check(ReferenceEquals(oldGraph,Find<SimpleEqDial>(PageContent)),"ANC change preserves the current EQ editor");
        PreviewPage("Advanced");Receive(0x404c,[1]);await Updated();
        Check(All<TextBlock>(PageContent).Any(t=>t.Text=="Advanced EQ · On"),"External Advanced EQ toggle updates visible status");
        var liveBands=EqBand.Default;liveBands[0]=liveBands[0] with{Gain=2};Receive(0x404d,Protocol.AdvancedPayload(liveBands));await Updated();
        Check(draft[0].Gain==2&&All<Slider>(PageContent).First().Value==2,"External advanced profile updates a clean editor");
        All<Slider>(PageContent).First().Value=4;
        liveBands[0]=liveBands[0] with{Gain=-2};Receive(0x404d,Protocol.AdvancedPayload(liveBands));await Updated();
        Check(client.State.Bands![0].Gain==-2&&draft[0].Gain==4&&All<Slider>(PageContent).First().Value==4,"Automatic sync preserves an unsaved advanced EQ draft");
        draftDirty=false;PreviewPage("Sound");busy=true;Receive(0xe003,[1,5]);await Updated();
        Check(!ModeSelected("Off"),"Device update is deferred during an app operation");
        busy=false;await Updated();Check(ModeSelected("Off"),"Deferred device update appears after app operation finishes");
        void RejectWrite(ushort write,byte[] payload,ushort read,string label)
        {
            try{client.ValidateWrite(write,payload,read);}
            catch(InvalidOperationException){Check(true,label);return;}
            throw new InvalidOperationException(label);
        }
        void CaptureWindow(string suffix)
        {
            var bitmap=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(this);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var output=File.Create(reportPath+suffix+".png");encoder.Save(output);
        }
        var photoHashes=new HashSet<string>();
        Width=385;await Idle();Height=800;await Idle();
        foreach(var model in DeviceCatalog.All)
        {
            client.SelectProfile(model);draft=EqBand.Default;draftDirty=false;
            Receive(0x4042,System.Text.Encoding.UTF8.GetBytes("1.0.2.0"));
            Receive(0x4007,model.Headphones?[1,6,75]:[3,2,75,3,80,4,90]);
            Receive(0x401f,[0]);Receive(0x4041,[2]);
            if(model.HasAdvancedEq(client.State.Firmware))Receive(0x404c,[0]);
            if(model.Supports(0xc01e,client.State.Firmware))Receive(0x401e,[1,model.ActiveAncLevels(client.State.Firmware)[0]]);
            if(model.Spatial.Length>0)Receive(0x404f,model.SpatialPayload(0));
            if(model.Bass)Receive(0x404e,[0,0]);
            var configured=model.Controls(client.State.Firmware).Where(c=>c.Custom).ToArray();
            var gestures=new List<byte>{(byte)configured.Length};
            foreach(var c in configured)gestures.AddRange(new byte[]{c.Device,c.Control,(byte)c.Type,c.Actions.OrderByDescending(a=>a.Name.Length).First().Code});
            Receive(0x4018,gestures.ToArray());await Updated();PreviewPage("Sound");await Idle();
            Check(DeviceName.Text==model.ShortName&&ProductPhoto.Source is BitmapImage photo&&photo.PixelWidth>0&&photo.UriSource.ToString().Contains(model.Id),"Correct model photo and name: "+model.Name);
            using(var resource=Application.GetResourceStream(new Uri("pack://application:,,,/"+model.ImageResource))!.Stream)
                photoHashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(resource)));
            Check(All<TextBlock>(PageContent).Any(t=>t.Text=="Bass enhancement")==model.Bass,"Model-specific bass card: "+model.Name);
            Check(All<TextBlock>(PageContent).Any(t=>t.Text=="Wearing detection")==model.InEar,"Model-specific wearing detection: "+model.Name);
            Check(model.Headphones?BatteryText(client.State).Contains("75%"):BatteryText(client.State).Contains("L 75%")&&BatteryText(client.State).Contains("R 80%")&&BatteryText(client.State).Contains("Case 90%"),"Correct single/stereo battery display: "+model.Name);
            CaptureWindow("."+model.Id+"-sound");
            PreviewPage("Equalizer");await Idle();
            Check(All<Button>(PageContent).Any(b=>b.Content as string=="Custom")==model.CustomEq,"Custom EQ button follows profile: "+model.Name);
            Check(All<Button>(PageContent).Any(b=>b.Content as string=="Advanced")==model.HasAdvancedEq(client.State.Firmware),"Advanced EQ tab follows profile: "+model.Name);
            PreviewPage("Controls");await Idle();CaptureWindow("."+model.Id+"-controls");
            Check(All<ComboBox>(PageContent).Count()==configured.Length,"All mapped controls render: "+model.Name);
            foreach(var c in configured)
                client.ValidateWrite(0xf003,[1,c.Device,c.Control,(byte)c.Type,c.Actions[0].Code],0xc018);
            Check(true,"Mapped gesture writes validate: "+model.Name);
            RejectWrite(0xf003,[1,7,1,2,1],0xc018,"Unmapped gesture writes rejected: "+model.Name);
            if(model.Bass)client.ValidateWrite(0xf051,[1,(byte)(model.BassLevels*model.BassStep)],0xc04e);
            else RejectWrite(0xf051,[1,5],0xc04e,"Unsupported bass writes rejected: "+model.Name);
            if(!model.CustomEq)RejectWrite(0xf041,Protocol.SimplePayload(1,0,0,model),0xc044,"Unsupported custom EQ writes rejected: "+model.Name);
            if(!model.HasAdvancedEq(client.State.Firmware))RejectWrite(0xf04f,[1,0],0xc04c,"Unsupported Advanced EQ writes rejected: "+model.Name);
            if(model.Id=="B192")
            {
                Receive(0x4068,[1]);await Updated();RejectWrite(0xf010,[0,0],0xc01f,"Flat EQ switch prevents sound writes");
                PreviewPage("Equalizer");await Idle();Check(All<TextBlock>(PageContent).Any(t=>t.Text=="Flat EQ is on")&&Choice("Balanced").Background!=lime,"Flat EQ bypass is visible on EQ page");
                Receive(0x4068,[0]);await Updated();
            }
            if(model.SpatialEqExclusive)
            {
                Receive(0x404f,model.SpatialPayload(1));await Updated();
                RejectWrite(0xf04f,[1,0],0xc04c,"Spatial/Advanced EQ interlock: "+model.Name);
                if(model.Bass)RejectWrite(0xf051,[1,2],0xc04e,"Spatial/bass interlock: "+model.Name);
                Receive(0x404f,model.SpatialPayload(0));await Updated();
            }
            foreach(double height in new[]{800.0,600.0})
            {
                Height=height;await Idle();
                foreach(string view in new[]{"Sound","Equalizer","Advanced","Controls","Explore","Connection"})
                {PreviewPage(view);await Idle();Check(PageScroll.ExtentWidth<=PageScroll.ViewportWidth+1,$"No horizontal overflow: {model.Name} / {view} / {height}");}
            }
            Height=800;await Idle();
        }
        Check(photoHashes.Count==DeviceCatalog.All.Count,"Every model has its own distinct embedded product photo");
        client.SelectProfile(DeviceCatalog.HeadphoneA);draft=EqBand.Default;draftDirty=false;await Updated();
        PreviewPage("Connection");await Idle();
        var profileSelector=Find<ComboBox>(PageContent,"DeviceProfileSelector");
        Check(profileSelector.Items.Count==11,"Settings lists all eleven Nothing audio profiles");
        profileSelector.SelectedItem=DeviceCatalog.All.Single(p=>p.Id=="B162");await Updated();
        Check(client.Profile.Id=="B162"&&DeviceName.Text=="Ear (a)","Settings profile selection updates device preview");
        PreviewPage("Connection");await Idle();Find<ComboBox>(PageContent,"DeviceProfileSelector").SelectedItem=DeviceCatalog.HeadphoneA;await Updated();
        foreach(string view in new[]{"Sound","Equalizer","Advanced","Controls","Explore","Connection"})
        {PreviewPage(view);await Idle();Check(PageScroll.ExtentWidth<=PageScroll.ViewportWidth+1,"No horizontal overflow: "+view);}
        Check(Find<GlassPanel>(PageContent).Effect!=null,"Frosted glass panels render with depth");
        Width=385;await Idle();Check(Math.Abs(ActualWidth/ActualHeight-.55)<.001&&Math.Abs(ActualHeight-700)<2,"Width resize preserves portrait ratio");
        Height=760;await Idle();Check(Math.Abs(ActualWidth/ActualHeight-.55)<.001&&Math.Abs(ActualWidth-418)<2,"Height resize preserves portrait ratio");
        Height=600;await Idle();
        foreach(string view in new[]{"Sound","Equalizer","Advanced","Controls","Explore","Connection"})
        {PreviewPage(view);await Idle();Check(PageScroll.ExtentWidth<=PageScroll.ViewportWidth+1,"No horizontal overflow at minimum size: "+view);}
        Check(Math.Abs(ActualWidth-330)<2&&Math.Abs(ActualHeight-600)<2,"Smallest window keeps portrait ratio");
        Check(VisualizerToggle.IsChecked==false&&FooterVisualizer.Visibility==Visibility.Collapsed&&GradientButton.IsVisible&&StatusLabel.IsVisible,"Audio visualizer defaults off with its footer controls and status available");
        Rect Bounds(FrameworkElement element)=>new(element.TranslatePoint(new Point(0,0),this),new Size(element.ActualWidth,element.ActualHeight));
        (Rect Navigation,Rect Toggle,Rect Gradient) FooterBounds()=> (Bounds((Border)Navigation.Parent),Bounds(VisualizerToggle),Bounds(GradientButton));
        bool SameBounds(Rect before,Rect after)=>Math.Abs(before.Left-after.Left)<=1&&Math.Abs(before.Top-after.Top)<=1&&Math.Abs(before.Width-after.Width)<=1&&Math.Abs(before.Height-after.Height)<=1;
        bool FooterMatches((Rect Navigation,Rect Toggle,Rect Gradient) before)
        {
            var after=FooterBounds();
            return SameBounds(before.Navigation,after.Navigation)&&SameBounds(before.Toggle,after.Toggle)&&SameBounds(before.Gradient,after.Gradient);
        }
        bool OverlaysPage(FrameworkElement element)
        {
            Rect bounds=Bounds(element),overlap=Rect.Intersect(bounds,Bounds(PageScroll));
            return !overlap.IsEmpty&&overlap.Width>=bounds.Width-1&&overlap.Height>=bounds.Height*.75;
        }
        bool ControlReceivesHit(FrameworkElement control)
        {
            Rect bounds=Bounds(control);
            var hit=InputHitTest(new Point(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2));
            return ReferenceEquals(hit,control)||(hit is Visual visual&&control.IsAncestorOf(visual));
        }
        bool FooterControlsOverlayPage()=>OverlaysPage(VisualizerToggle)&&OverlaysPage(GradientButton)&&ControlReceivesHit(VisualizerToggle)&&ControlReceivesHit(GradientButton);
        var minimumFooter=FooterBounds();
        Check(OverlaysPage((Border)Navigation.Parent),"Navigation floats over the scroll viewport at minimum size");
        Check(FooterControlsOverlayPage(),"Floating footer controls receive input above the scroll viewport at minimum size");
        string footerStatus=StatusLabel.Text;
        VisualizerToggle.IsChecked=true;VisualizerToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Idle();
        Check(FooterVisualizer.IsVisible&&preferencesStore.Load().AudioVisualizerEnabled,"Enabling the audio visualizer displays the bars and saves the preference");
        Check(FooterMatches(minimumFooter),"Enabling the visualizer keeps navigation and footer controls static at minimum size");
        Check(OverlaysPage(FooterVisualizer)&&FooterControlsOverlayPage(),"Enabled visualizer and controls float over the scroll viewport at minimum size");
        Check(visualizerCapture!=null&&visualizerTimer.IsEnabled,"Enabling the visible visualizer starts audio capture and rendering");
        Rect bars=Bounds(FooterVisualizer),toggleBounds=Bounds(VisualizerToggle),gradientBounds=Bounds(GradientButton);
        Rect navigationBounds=Bounds((Border)Navigation.Parent);
        Check(Math.Abs(ActualWidth-330)<2&&Math.Abs(ActualHeight-600)<2&&bars.Width>ActualWidth/2&&bars.Height>10&&Math.Abs(bars.Top-navigationBounds.Bottom)<=4&&bars.Bottom>=ActualHeight-12,"Audio visualizer spans the footer directly beneath the navigation at minimum size");
        Check(toggleBounds.Left>=bars.Right-1&&gradientBounds.Left>=bars.Right-1&&Math.Max(toggleBounds.Right,gradientBounds.Right)<=ActualWidth&&VisualizerToggle.IsVisible&&GradientButton.IsVisible,"Both visualizer controls fit to the right of the bars");
        Check(StatusLabel.Visibility==Visibility.Collapsed&&StatusLabel.Text==footerStatus,"Enabling the visualizer collapses the status text while preserving its message");
        foreach(string view in new[]{"Sound","Equalizer","Advanced","Controls","Explore","Connection"})
        {PreviewPage(view);await Idle();Check(FooterVisualizer.IsVisible&&PageScroll.ExtentWidth<=PageScroll.ViewportWidth+1,"Enabled visualizer fits minimum navigation layout: "+view);}
        PageScroll.ScrollToEnd();await Idle();
        Check(PageScroll.ScrollableHeight>0&&Bounds(PageContent).Bottom<=Bounds((Border)Navigation.Parent).Top+1,"The page can scroll its final content above the floating navigation and visualizer");
        PageScroll.ScrollToTop();await Idle();
        var gradientsSeen=new HashSet<string>{FooterVisualizer.GradientName};
        for(int i=0;i<2;i++)
        {
            string previousGradient=FooterVisualizer.GradientName;
            Brush previousBrush=FooterVisualizer.GradientBrush;
            GradientButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Idle();
            Check(FooterVisualizer.GradientName!=previousGradient&&preferencesStore.Load().AudioVisualizerGradient==FooterVisualizer.GradientName,"Gradient control cycles the palette and saves the selection");
            Check(FooterVisualizer.GradientBrush!=previousBrush&&GradientSwatch.Background==FooterVisualizer.GradientBrush,"Gradient swatch reflects the selected bar colors");
            gradientsSeen.Add(FooterVisualizer.GradientName);
        }
        Check(gradientsSeen.Count==3,"At least three distinct audio visualizer gradients are available");
        var syntheticVisualizer=new AudioVisualizer{Width=256,Height=28};
        syntheticVisualizer.Measure(new Size(256,28));syntheticVisualizer.Arrange(new Rect(0,0,256,28));
        byte[] RenderBars()
        {
            syntheticVisualizer.UpdateLayout();
            var bitmap=new RenderTargetBitmap(256,28,96,96,PixelFormats.Pbgra32);bitmap.Render(syntheticVisualizer);
            var pixels=new byte[256*28*4];bitmap.CopyPixels(pixels,256*4,0);return pixels;
        }
        int LitPixelsInBar(byte[] pixels,int x)=>Enumerable.Range(0,28).Count(y=>pixels[(y*256+x)*4+3]>127);
        var idlePixels=RenderBars();
        var sampleLevels=Enumerable.Range(0,AudioSpectrum.BarCount).Select(i=>i%2==0?1f:.25f).ToArray();
        syntheticVisualizer.UpdateLevels(sampleLevels);var playingPixels=RenderBars();
        Check(LitPixelsInBar(idlePixels,1)==1&&LitPixelsInBar(playingPixels,1)>LitPixelsInBar(playingPixels,5)&&LitPixelsInBar(playingPixels,5)>1&&LitPixelsInBar(playingPixels,3)==0,"Synthetic spectrum renders separated rectangular bars with different heights from the baseline");
        syntheticVisualizer.Reset();Check(RenderBars().SequenceEqual(idlePixels),"The visualizer returns to its resting baseline after clearing the spectrum");
        FooterVisualizer.UpdateLevels(sampleLevels);UpdateLayout();CaptureWindow(".visualizer");
        string visualizerSettings=reportPath+".visualizer-settings.json";
        new PreferencesStore(visualizerSettings).Save(preferencesStore.Load());
        var visualizerWindow=new MainWindow(visualizerSettings,new SmokeStartupRegistration(),new SmokeAppUpdates());
        Check(visualizerWindow.VisualizerToggle.IsChecked==true&&visualizerWindow.FooterVisualizer.GradientName==FooterVisualizer.GradientName&&visualizerWindow.StatusLabel.Visibility==Visibility.Collapsed,"Saved audio visualizer preferences and hidden status are restored in a new window");
        visualizerWindow.ExitApplication();
        VisualizerToggle.IsChecked=false;VisualizerToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Idle();
        Check(FooterMatches(minimumFooter),"Disabling the visualizer keeps navigation and footer controls static at minimum size");
        Check(FooterVisualizer.Visibility==Visibility.Collapsed&&!preferencesStore.Load().AudioVisualizerEnabled&&StatusLabel.IsVisible&&StatusLabel.Text==footerStatus,"Disabling the visualizer restores the status footer and saves the preference");
        Check(visualizerCapture==null&&!visualizerTimer.IsEnabled,"Disabling the visualizer stops audio capture and rendering");
        Height=Math.Min(800,MaxHeight);await Idle();
        var normalFooter=FooterBounds();
        Check(OverlaysPage((Border)Navigation.Parent),"Navigation floats over the scroll viewport at normal size");
        Check(FooterControlsOverlayPage(),"Floating footer controls receive input above the scroll viewport at normal size");
        VisualizerToggle.IsChecked=true;VisualizerToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Idle();
        Check(FooterMatches(normalFooter),"Enabling the visualizer keeps navigation and footer controls static at normal size");
        Check(OverlaysPage(FooterVisualizer)&&FooterControlsOverlayPage(),"Enabled visualizer and controls float over the scroll viewport at normal size");
        WindowState=WindowState.Minimized;await Idle();
        Check(visualizerCapture==null&&!visualizerTimer.IsEnabled,"Minimizing the window pauses audio capture and rendering");
        WindowState=WindowState.Normal;await Idle();
        Check(visualizerCapture!=null&&visualizerTimer.IsEnabled,"Restoring the window resumes the enabled visualizer");
        var restoredFooter=FooterBounds();
        VisualizerToggle.IsChecked=false;VisualizerToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Idle();
        Check(FooterMatches(restoredFooter),"Disabling the visualizer keeps navigation and footer controls static at normal size");
        Height=800;await Idle();
        InitializeTray();Check(tray?.Visible==true,"Tray icon created");
        MinimizeButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Idle();
        Check(WindowState==WindowState.Minimized,"Custom minimize button works");
        ShowFromTray();await Idle();Check(IsVisible&&ShowInTaskbar&&WindowState==WindowState.Normal,"Restore from tray works");
        PreviewPage("Connection");await Idle();
        var updates=(SmokeAppUpdates)appUpdates;
        Check(updates.Checks==0,"Opening Settings does not contact GitHub automatically");
        Check(Find<Button>(PageContent,"CheckForUpdatesButton").Content is string updateLabel&&updateLabel=="Check for updates","Settings includes Check for updates button");
        await CheckForUpdatesAsync();Check(updateStatus.Contains("up to date")&&availableUpdate==null,"Up-to-date response is shown in Settings");
        updates.ReleaseAvailable=true;await CheckForUpdatesAsync();
        Check(availableUpdate!=null&&updateAction?.Content is string downloadLabel&&downloadLabel=="Download and restart","New release offers Download and restart");
        updates.FailDownload=true;await DownloadAndRestartAsync();
        Check(!windowClosed&&updates.Installs==0&&updateStatus.Contains("not installed"),"Failed download leaves the app open and does not start installation");
        updates.FailDownload=false;updates.FailCheck=true;await CheckForUpdatesAsync();
        Check(availableUpdate==null&&updateStatus.Contains("Could not check"),"Update check failure can be retried without an install");
        updates.FailCheck=false;
        var startup=Find<ToggleButton>(PageContent,"StartWithWindowsToggle");
        Check(startup.IsChecked==false&&startup.Style==FindResource("GlassSwitch"),"Start with Windows defaults off and uses a glass toggle");
        startup.IsChecked=true;startup.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Check(startupRegistration.Enabled,"Startup toggle registers startup using an isolated fake service");
        Render();startup=Find<ToggleButton>(PageContent,"StartWithWindowsToggle");
        Check(startup.IsChecked==true,"Startup toggle reflects the actual registration on redraw");
        ((SmokeStartupRegistration)startupRegistration).FailNext=true;
        startup.IsChecked=false;startup.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Check(startup.IsChecked==true&&startupRegistration.Enabled&&StatusLabel.Text.Contains("Could not change"),"Failed startup change restores the previous toggle state");
        startup.IsChecked=false;startup.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Check(!startupRegistration.Enabled,"Startup toggle removes registration");
        Check(WindowsStartupRegistration.CommandFor(@"C:\Apps with spaces\NothingOnWindows.exe")=="\"C:\\Apps with spaces\\NothingOnWindows.exe\" --startup","Startup command quotes the executable and includes tray-start argument");
        bool invalidStartup=false;try{WindowsStartupRegistration.CommandFor("relative.exe");}catch(IOException){invalidStartup=true;}
        Check(invalidStartup,"Startup rejects a relative executable path");
        invalidStartup=false;try{WindowsStartupRegistration.CommandFor("C:\\"+new string('a',255)+"\\NothingOnWindows.exe");}catch(IOException){invalidStartup=true;}
        Check(invalidStartup,"Startup rejects commands beyond the Windows Run limit");
        HideForWindowsStartup();await Idle();
        Check(!IsVisible&&tray?.Visible==true,"Windows startup launch can remain quietly in the tray");
        ShowFromTray();await Idle();
        var checkbox=Find<ToggleButton>(PageContent,"CloseToTrayToggle");
        Check(checkbox is not CheckBox&&checkbox.Style==FindResource("GlassSwitch"),"Close-to-tray uses accessible glass toggle");
        checkbox.IsChecked=true;checkbox.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Check(preferences.CloseToTray&&preferencesStore.Load().CloseToTray,"Close-to-tray preference persists");
        CloseButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Idle();
        Check(!IsVisible&&!ShowInTaskbar&&tray?.Visible==true,"Custom close hides to tray when enabled");
        tray!.InvokeMenu(0);await Idle();Check(IsVisible&&ShowInTaskbar,"Tray Open menu reopens hidden app");
        tray.InvokeMenu(1);await Idle();Check(page=="Connection","Tray Settings menu opens settings");
        PreviewPage("Connection");await Idle();checkbox=Find<ToggleButton>(PageContent,"CloseToTrayToggle");checkbox.IsChecked=false;checkbox.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Check(!preferences.CloseToTray&&!preferencesStore.Load().CloseToTray,"Close-to-tray preference can be disabled");
        checkbox.IsChecked=true;checkbox.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        bool closed=false;Closed+=(_,_)=>closed=true;tray!.InvokeMenu(3);await Idle();
        Check(closed&&tray==null,"Explicit Exit closes and disposes tray even when close-to-tray is enabled");
        string defaultSettings=reportPath+".default-settings.json";new PreferencesStore(defaultSettings).Save(new AppPreferences());
        var normalClose=new MainWindow(defaultSettings,new SmokeStartupRegistration());bool normalClosed=false;normalClose.Closed+=(_,_)=>normalClosed=true;normalClose.Show();await Idle();normalClose.InitializeTray();
        normalClose.CloseButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Idle();
        Check(normalClosed&&normalClose.tray==null,"Custom close exits and disposes tray when preference is disabled");
        var installService=new SmokeAppUpdates{ReleaseAvailable=true};
        var installWindow=new MainWindow(defaultSettings,new SmokeStartupRegistration(),installService);bool installClosed=false;
        installWindow.Closed+=(_,_)=>installClosed=true;installWindow.Show();await Idle();installWindow.InitializeTray();
        installWindow.preferences=installWindow.preferences with{CloseToTray=true};
        await installWindow.CheckForUpdatesAsync();await installWindow.DownloadAndRestartAsync();
        Check(installService.Installs==1&&installClosed&&installWindow.tray==null,"Verified update hands off installation and exits even with close-to-tray enabled");
        string automaticSettings=reportPath+".automatic-updates.settings.json";
        new PreferencesStore(automaticSettings).Save(new AppPreferences{CloseToTray=true,CheckUpdatesAtStartup=true,LastDeviceId="synthetic-device"});
        var automaticService=new SmokeAppUpdates{ReleaseAvailable=true};
        var automaticWindow=new MainWindow(automaticSettings,new SmokeStartupRegistration(),automaticService);
        int notices=0;Action? openNotice=null;
        automaticWindow.updateNotificationOverride=(version,open)=>{notices++;openNotice=open;};
        automaticWindow.Show();await Idle();automaticWindow.InitializeTray();automaticWindow.HideForWindowsStartup();
        await automaticWindow.CheckForUpdatesAtStartupAsync();
        Check(automaticService.Checks==1&&notices==1&&automaticWindow.availableUpdate!=null,"Enabled startup check discovers and notifies about a new release");
        Check(!automaticWindow.IsVisible&&automaticWindow.UpdateBanner.Visibility==Visibility.Visible,"Startup check leaves the tray-started window hidden and retains an in-app notice");
        await automaticWindow.CheckForUpdatesAtStartupAsync();
        Check(automaticService.Checks==1,"Startup update check runs once per app instance");
        Check(automaticService.Downloads==0&&automaticService.Installs==0,"Automatic checking never downloads or installs a release");
        openNotice!();await Idle();
        Check(automaticWindow.IsVisible&&automaticWindow.page=="Connection","Clicking the notification opens Settings without installing");
        automaticWindow.PreviewPage("Sound");automaticWindow.UpdateBanner.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Idle();
        Check(automaticWindow.page=="Connection","Persistent update banner opens update settings");
        await automaticWindow.CheckForUpdatesAsync(true);
        Check(notices==1,"The same release is notified only once per app run");
        var automaticToggle=Find<ToggleButton>(automaticWindow.PageContent,"AutomaticUpdatesToggle");
        Check(automaticToggle.Style==automaticWindow.FindResource("GlassSwitch")&&automaticToggle.IsChecked==true,"Automatic update preference uses the accessible glass toggle");
        automaticToggle.IsChecked=false;automaticToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Idle();
        Check(!automaticWindow.preferencesStore.Load().CheckUpdatesAtStartup&&automaticWindow.preferences.CloseToTray&&automaticWindow.preferences.LastDeviceId=="synthetic-device","Disabling startup checks persists and preserves other preferences");
        int checksBeforeEnable=automaticService.Checks;
        automaticToggle.IsChecked=true;automaticToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));await Idle();
        Check(automaticWindow.preferencesStore.Load().CheckUpdatesAtStartup&&automaticService.Checks==checksBeforeEnable+1,"Enabling startup checks saves the choice and checks immediately");
        automaticWindow.Height=600;await Idle();
        foreach(string view in new[]{"Sound","Equalizer","Advanced","Controls","Explore","Connection"})
        {automaticWindow.PreviewPage(view);await Idle();Check(automaticWindow.PageScroll.ExtentWidth<=automaticWindow.PageScroll.ViewportWidth+1,"Update banner fits minimum portrait layout: "+view);}
        automaticWindow.ExitApplication();await Idle();
        var disabledService=new SmokeAppUpdates();
        var disabledWindow=new MainWindow(defaultSettings,new SmokeStartupRegistration(),disabledService);
        disabledWindow.updateNotificationOverride=(_,_)=>throw new InvalidOperationException("Unexpected notification");
        await disabledWindow.CheckForUpdatesAtStartupAsync();
        Check(disabledService.Checks==0&&!disabledWindow.preferences.CheckUpdatesAtStartup,"Default-off startup check does not contact GitHub");
        await disabledWindow.CheckForUpdatesAsync();Check(disabledService.Checks==1,"Manual update check remains available when startup checks are off");
        disabledWindow.ExitApplication();
        var quietService=new SmokeAppUpdates();
        var quietWindow=new MainWindow(automaticSettings,new SmokeStartupRegistration(),quietService);int quietNotices=0;
        quietWindow.updateNotificationOverride=(_,_)=>quietNotices++;
        await quietWindow.CheckForUpdatesAtStartupAsync();
        Check(quietNotices==0&&quietWindow.UpdateBanner.Visibility==Visibility.Collapsed,"Up-to-date startup checks stay quiet");
        quietService.FailCheck=true;string quietStatus=quietWindow.StatusLabel.Text;await quietWindow.CheckForUpdatesAsync(true);
        Check(quietNotices==0&&quietWindow.StatusLabel.Text==quietStatus&&quietWindow.updateStatus.Contains("Could not check"),"Background check failure stays in Settings without interrupting device status");
        quietWindow.ExitApplication();
        var delayedService=new SmokeAppUpdates{Gate=new TaskCompletionSource<AppRelease?>(TaskCreationOptions.RunContinuationsAsynchronously)};
        var delayedWindow=new MainWindow(automaticSettings,new SmokeStartupRegistration(),delayedService);int delayedNotices=0;
        delayedWindow.updateNotificationOverride=(_,_)=>delayedNotices++;
        var delayedCheck=delayedWindow.CheckForUpdatesAtStartupAsync();
        await delayedWindow.CheckForUpdatesAsync();Check(delayedService.Checks==1,"Manual checking shares a pending startup check instead of duplicating requests");
        delayedWindow.preferences=delayedWindow.preferences with{CheckUpdatesAtStartup=false};
        delayedService.Gate.SetResult(SmokeAppUpdates.NewRelease);await delayedCheck;
        Check(delayedNotices==0,"Turning off the preference during a check suppresses its notification");
        delayedWindow.ExitApplication();
        var closingService=new SmokeAppUpdates{Gate=new TaskCompletionSource<AppRelease?>(TaskCreationOptions.RunContinuationsAsynchronously)};
        var closingWindow=new MainWindow(automaticSettings,new SmokeStartupRegistration(),closingService);int closingNotices=0;
        closingWindow.updateNotificationOverride=(_,_)=>closingNotices++;
        var closingCheck=closingWindow.CheckForUpdatesAtStartupAsync();closingWindow.ExitApplication();await closingCheck;
        Check(closingNotices==0&&closingWindow.availableUpdate==null,"Closing cancels a pending startup check without a late notification");
        File.WriteAllText(reportPath,JsonSerializer.Serialize(new{passed=checks.Count,checks,syntheticPresetData=true,syntheticDeviceUpdates=true,deviceProfiles=DeviceCatalog.All.Count,modelImages=photoHashes.Count,headphoneWrites=false},new JsonSerializerOptions{WriteIndented=true}));
    }
    private static class NativeSmoke
    {
        [StructLayout(LayoutKind.Sequential)]internal struct Rect{public int Left,Top,Right,Bottom;}
        [DllImport("user32.dll")]internal static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam);
    }
}

internal sealed class SmokeStartupRegistration : IStartupRegistration
{
    public bool Enabled {get;private set;}
    public bool FailNext {get;set;}
    public void SetEnabled(bool enabled)
    {
        if(FailNext){FailNext=false;throw new IOException("Simulated Windows startup access failure.");}
        Enabled=enabled;
    }
}

internal sealed class SmokeAppUpdates:IAppUpdates
{
    public int Checks {get;private set;}
    public int Installs {get;private set;}
    public int Downloads {get;private set;}
    public TaskCompletionSource<AppRelease?>? Gate {get;set;}
    public static AppRelease NewRelease=>new("v9.0.0",new Version(9,0,0),"test.zip",new Uri("https://github.com/DotsIsDev/NothingOnWindows/releases/tag/v9.0.0"),new string('a',64),1);
    public bool ReleaseAvailable {get;set;}
    public bool FailCheck {get;set;}
    public bool FailDownload {get;set;}
    public Task<AppRelease?> CheckAsync(Version current,CancellationToken token)
    {
        Checks++;if(FailCheck)throw new IOException("Simulated offline check.");
        return Gate?.Task.WaitAsync(token)??Task.FromResult<AppRelease?>(ReleaseAvailable?NewRelease:null);
    }
    public Task<PreparedUpdate> DownloadAsync(AppRelease release,IProgress<int> progress,CancellationToken token)
    {Downloads++;if(FailDownload)throw new IOException("Simulated download failure.");progress.Report(100);return Task.FromResult(new PreparedUpdate("synthetic-update",release.Version.ToString()));}
    public void BeginInstall(PreparedUpdate update,string targetDirectory)=>Installs++;
}
