using System;
using System.Collections.Generic;
using System.Linq;
using MediaBrowser.Model.Dlna;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.MediaInfo;
using MediaBrowser.Model.Services;

namespace Emby.LgDtsEnabler
{
    public class LgDtsPlaybackRequestFilter : IHasRequestFilter
    {
        private readonly ILogger _logger;
        private readonly Func<PluginOptions> _optionsProvider;

        private static readonly string[] TargetContainers =
        {
            "mkv", "mp4", "m4v", "ts", "mpegts", "m2ts", "mov"
        };

        public LgDtsPlaybackRequestFilter(ILogger logger)
            : this(logger, () => Plugin.Instance?.CurrentOptions ?? new PluginOptions())
        {
        }

        public LgDtsPlaybackRequestFilter(ILogger logger, Func<PluginOptions> optionsProvider)
        {
            _logger = logger;
            _optionsProvider = optionsProvider;
        }

        public void RequestFilter(IRequest req, IResponse res, object requestDto)
        {
            try
            {
                if (!(requestDto is PlaybackInfoRequest playbackReq) || playbackReq.DeviceProfile == null)
                {
                    return;
                }

                var options = _optionsProvider?.Invoke();
                if (options == null || (!options.EnableDts && !options.EnableTrueHd))
                {
                    return;
                }

                if (!IsTargetLgDevice(req, options))
                {
                    return;
                }

                var directPlayCodecs = new List<string>();
                if (options.EnableDts)
                {
                    directPlayCodecs.Add("dts");
                    directPlayCodecs.Add("dca");
                }
                if (options.EnableTrueHd)
                {
                    directPlayCodecs.Add("truehd");
                    directPlayCodecs.Add("mlp");
                }

                var profile = playbackReq.DeviceProfile;
                if (options.VerboseLogging)
                {
                    LogProfileSummary("BEFORE", profile);
                }

                int modifiedDirectPlay = 0;
                if (profile.DirectPlayProfiles != null && directPlayCodecs.Count > 0)
                {
                    foreach (var dp in profile.DirectPlayProfiles)
                    {
                        if (dp == null || dp.Type != DlnaProfileType.Video)
                        {
                            continue;
                        }

                        if (!MatchesTargetContainerOrDolby(dp.Container, dp.AudioCodec))
                        {
                            continue;
                        }

                        var updatedAudio = AppendCodecs(dp.AudioCodec, directPlayCodecs);
                        if (!string.Equals(updatedAudio, dp.AudioCodec, StringComparison.Ordinal))
                        {
                            dp.AudioCodec = updatedAudio;
                            modifiedDirectPlay++;
                        }
                    }
                }

                int modifiedTranscode = 0;
                if (options.EnableDts && profile.TranscodingProfiles != null)
                {
                    var transcodeCodecs = new[] { "dts", "dca" };
                    foreach (var tp in profile.TranscodingProfiles)
                    {
                        if (tp == null || tp.Type != DlnaProfileType.Video)
                        {
                            continue;
                        }

                        var c = (tp.Container ?? string.Empty).ToLowerInvariant();
                        if (c == "ts" || c == "mpegts" || c == "mkv")
                        {
                            var updatedAudio = AppendCodecs(tp.AudioCodec, transcodeCodecs);
                            if (!string.Equals(updatedAudio, tp.AudioCodec, StringComparison.Ordinal))
                            {
                                tp.AudioCodec = updatedAudio;
                                modifiedTranscode++;
                            }
                        }
                    }
                }

                if (options.VerboseLogging)
                {
                    LogProfileSummary("AFTER", profile);
                }

                if (modifiedDirectPlay > 0 || modifiedTranscode > 0)
                {
                    _logger.Info(
                        "LgDtsEnabler: patched PlaybackInfo for item {0} (DirectPlayProfiles={1}, TranscodingProfiles={2})",
                        playbackReq.Id ?? "?",
                        modifiedDirectPlay,
                        modifiedTranscode);
                }
            }
            catch (Exception ex)
            {
                _logger.Error("LgDtsEnabler: RequestFilter error (ignored, falling back to stock behavior): {0}", ex.Message);
            }
        }

        private static bool IsTargetLgDevice(IRequest req, PluginOptions options)
        {
            if (req == null)
            {
                return false;
            }

            var client = string.Concat(
                req.QueryString?["X-Emby-Client"] ?? string.Empty, " ",
                req.Headers?["X-Emby-Client"] ?? string.Empty, " ",
                req.Authorization ?? string.Empty);

            if (options.EnableForAllLgTvs)
            {
                return client.IndexOf("Emby for LG", StringComparison.OrdinalIgnoreCase) >= 0;
            }

            if (string.IsNullOrWhiteSpace(options.TargetDevices))
            {
                return false;
            }

            var haystack = string.Concat(
                req.QueryString?["X-Emby-Device-Name"] ?? string.Empty, " ",
                req.QueryString?["X-Emby-Device-Id"] ?? string.Empty, " ",
                client, " ",
                req.Headers?["X-Emby-Device-Name"] ?? string.Empty, " ",
                req.Headers?["X-Emby-Device-Id"] ?? string.Empty);

            if (string.IsNullOrWhiteSpace(haystack))
            {
                return false;
            }

            var lines = options.TargetDevices.Split(new[] { '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var raw in lines)
            {
                var matcher = raw.Trim();
                if (matcher.Length == 0 || matcher.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                if (haystack.IndexOf(matcher, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool MatchesTargetContainerOrDolby(string container, string audioCodec)
        {
            if (!string.IsNullOrEmpty(container))
            {
                var parts = container.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var p in parts)
                {
                    var trimmed = p.Trim().ToLowerInvariant();
                    for (int i = 0; i < TargetContainers.Length; i++)
                    {
                        if (trimmed == TargetContainers[i])
                        {
                            return true;
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(audioCodec))
            {
                if (audioCodec.IndexOf("ac3", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    audioCodec.IndexOf("eac3", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static string AppendCodecs(string existing, IEnumerable<string> toAdd)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(existing))
            {
                foreach (var part in existing.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var trimmed = part.Trim();
                    if (trimmed.Length > 0 && seen.Add(trimmed))
                    {
                        list.Add(trimmed);
                    }
                }
            }

            foreach (var codec in toAdd)
            {
                if (seen.Add(codec))
                {
                    list.Add(codec);
                }
            }

            return string.Join(",", list);
        }

        private void LogProfileSummary(string tag, DeviceProfile profile)
        {
            try
            {
                _logger.Info("LgDtsEnabler [{0}] ProfileName={1}", tag, profile.Name ?? "(null)");
                if (profile.DirectPlayProfiles != null)
                {
                    foreach (var dp in profile.DirectPlayProfiles)
                    {
                        if (dp != null && dp.Type == DlnaProfileType.Video)
                        {
                            _logger.Info(
                                "LgDtsEnabler [{0}] DirectPlay Video: Container={1} | Video={2} | Audio={3}",
                                tag,
                                dp.Container ?? "*",
                                dp.VideoCodec ?? "*",
                                dp.AudioCodec ?? "*");
                        }
                    }
                }

                if (profile.CodecProfiles != null)
                {
                    foreach (var cp in profile.CodecProfiles)
                    {
                        if (cp != null && cp.Type == CodecType.VideoAudio)
                        {
                            var conds = cp.Conditions == null
                                ? ""
                                : string.Join("; ", cp.Conditions.Select(c => $"{c.Property} {c.Condition} {c.Value}"));
                            _logger.Info(
                                "LgDtsEnabler [{0}] CodecProfile VideoAudio: Codec={1} | Container={2} | Conditions={3}",
                                tag,
                                cp.Codec ?? "*",
                                cp.Container ?? "*",
                                conds);
                        }
                    }
                }
            }
            catch
            {
                // Ignore logging errors.
            }
        }
    }
}
