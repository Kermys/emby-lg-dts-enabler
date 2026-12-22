using System;
using System.IO;
using MediaBrowser.Common;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Drawing;

namespace Emby.LgDtsEnabler
{
    public class Plugin : BasePluginSimpleUI<PluginOptions>, IHasThumbImage
    {
        public static Plugin Instance { get; private set; }

        public Plugin(IApplicationHost applicationHost)
            : base(applicationHost)
        {
            Instance = this;
        }

        public override Guid Id => new Guid("a7e3d4c1-9b52-4f88-8c1e-2f4d9a6b3e05");

        public override string Name => "LG webOS DTS & TrueHD Enabler";

        public override string Description =>
            "Augments LG webOS DeviceProfiles in PlaybackInfo requests so rooted LG TVs with dts_restore_plus can Direct Play DTS, DTS-HD MA, and Dolby TrueHD without server transcoding.";

        public PluginOptions CurrentOptions => GetOptions();

        public Stream GetThumbImage()
        {
            var type = GetType();
            return type.Assembly.GetManifestResourceStream(type.Namespace + ".thumb.png");
        }

        public ImageFormat ThumbImageFormat => ImageFormat.Png;
    }
}
