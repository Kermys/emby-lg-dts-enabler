using System.ComponentModel;
using Emby.Web.GenericEdit;
using MediaBrowser.Model.Attributes;

namespace Emby.LgDtsEnabler
{
    public class PluginOptions : EditableOptionsBase
    {
        public override string EditorTitle => "LG webOS DTS & TrueHD Enabler";

        public override string EditorDescription =>
            "Overrides the LG webOS DeviceProfile in PlaybackInfo requests so rooted LG TVs running dts_restore_plus can Direct Play DTS, DTS-HD MA, and Dolby TrueHD without server-side audio transcoding.";

        [DisplayName("Enable for all LG webOS TVs (Emby for LG)")]
        [Description("Applies the DTS/TrueHD override to every client identifying as 'Emby for LG'. Leave unchecked to restrict the override to the specific devices listed below.")]
        public bool EnableForAllLgTvs { get; set; } = false;

        [DisplayName("Target LG Devices (Model, Device Name, or Device ID)")]
        [Description("One entry per line (case-insensitive match against Device Name, Device ID, or Authorization header). Examples: OLED55G5, OLED65C5, or an exact Device ID from Emby Dashboard -> Devices.")]
        [EditMultiline(4)]
        public string TargetDevices { get; set; } = string.Empty;

        [DisplayName("Enable DTS / DTS-HD Direct Play")]
        [Description("Adds dts and dca to video DirectPlayProfiles (mkv, mp4, m4v, ts, mpegts, m2ts, mov) and ts/mkv TranscodingProfiles.")]
        public bool EnableDts { get; set; } = true;

        [DisplayName("Enable Dolby TrueHD / MLP Direct Play")]
        [Description("Adds truehd and mlp to video DirectPlayProfiles (mkv, mp4, m4v, ts, mpegts, m2ts, mov). Recommended for eARC receivers with dts_restore_plus.")]
        public bool EnableTrueHd { get; set; } = true;

        [DisplayName("Prevent LG webOS AC3 fallback on default TrueHD tracks")]
        [Description("Works around a webOS Chromium audioTracks bug where multi-track MKVs with TrueHD + AC3 tracks switch to AC3 1s after playback starts. Hides secondary audio tracks only in IsPlayback=true responses when the first audio track is TrueHD.")]
        public bool PreventTrueHdAc3Fallback { get; set; } = true;

        [DisplayName("Log DeviceProfile Diagnostics")]
        [Description("Logs BEFORE/AFTER DirectPlayProfiles and CodecProfiles to embyserver.txt for troubleshooting.")]
        public bool VerboseLogging { get; set; } = false;
    }
}
