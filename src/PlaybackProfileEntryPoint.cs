using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Net;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.MediaInfo;
using MediaBrowser.Model.Services;

namespace Emby.LgDtsEnabler
{
    public class PlaybackProfileEntryPoint : IServerEntryPoint
    {
        private readonly IHttpServer _httpServer;
        private readonly ILogger _logger;
        private readonly LgDtsPlaybackRequestFilter _filter;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        public PlaybackProfileEntryPoint(IHttpServer httpServer, ILogManager logManager)
        {
            _httpServer = httpServer;
            _logger = logManager.GetLogger("LgDtsEnabler");
            _filter = new LgDtsPlaybackRequestFilter(_logger);
        }

        public void Run()
        {
            _logger.Info("LgDtsEnabler starting: hooking PlaybackInfo RestPath filters & response guard...");
            if (!TryHook())
            {
                _ = Task.Run(async () =>
                {
                    for (int attempt = 1; attempt <= 15 && !_cts.IsCancellationRequested; attempt++)
                    {
                        try
                        {
                            await Task.Delay(2000, _cts.Token).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException)
                        {
                            return;
                        }

                        if (TryHook())
                        {
                            return;
                        }
                    }

                    _logger.Warn("LgDtsEnabler: could not locate PlaybackInfo routes after 15 attempts.");
                });
            }
        }

        private bool TryHook()
        {
            try
            {
                if (_httpServer == null)
                {
                    _logger.Warn("LgDtsEnabler: IHttpServer is null.");
                    return false;
                }

                var serverType = _httpServer.GetType();
                var scProp = serverType.GetProperty("ServiceController", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                var serviceController = scProp?.GetValue(_httpServer);
                if (serviceController == null)
                {
                    return false;
                }

                bool routesHooked = HookRestPaths(serviceController);
                if (routesHooked)
                {
                    HookPlaybackResponseExecMap(serviceController);
                }

                return routesHooked;
            }
            catch (Exception ex)
            {
                _logger.Error("LgDtsEnabler: error while hooking ServiceController: {0}", ex.ToString());
                return false;
            }
        }

        private bool HookRestPaths(object serviceController)
        {
            var mapField = serviceController.GetType().GetField("RestPathMap", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var restPathMap = mapField?.GetValue(serviceController) as IDictionary;
            if (restPathMap == null || restPathMap.Count == 0)
            {
                return false;
            }

            int hooked = 0;
            foreach (DictionaryEntry entry in restPathMap)
            {
                if (!(entry.Value is IEnumerable list))
                {
                    continue;
                }

                foreach (var restPath in list)
                {
                    if (restPath == null)
                    {
                        continue;
                    }

                    var rpType = restPath.GetType();
                    var reqTypeProp = rpType.GetProperty("RequestType", BindingFlags.Public | BindingFlags.Instance);
                    var reqType = reqTypeProp?.GetValue(restPath) as Type;
                    if (reqType == null || !typeof(PlaybackInfoRequest).IsAssignableFrom(reqType))
                    {
                        continue;
                    }

                    var filtersProp = rpType.GetProperty("RequestFilters", BindingFlags.Public | BindingFlags.Instance);
                    if (filtersProp == null || !filtersProp.CanWrite)
                    {
                        continue;
                    }

                    var existing = filtersProp.GetValue(restPath) as IHasRequestFilter[];
                    var updated = new List<IHasRequestFilter>();
                    bool alreadyHooked = false;

                    if (existing != null)
                    {
                        foreach (var f in existing)
                        {
                            if (f is LgDtsPlaybackRequestFilter)
                            {
                                alreadyHooked = true;
                            }
                            updated.Add(f);
                        }
                    }

                    if (!alreadyHooked)
                    {
                        updated.Add(_filter);
                        filtersProp.SetValue(restPath, updated.ToArray());
                        hooked++;

                        var pathProp = rpType.GetProperty("Path", BindingFlags.Public | BindingFlags.Instance);
                        var pathStr = pathProp?.GetValue(restPath) as string ?? "(unknown)";
                        _logger.Info("LgDtsEnabler: hooked RestPath {0} ({1})", pathStr, reqType.Name);
                    }
                }
            }

            if (hooked > 0)
            {
                _logger.Info("LgDtsEnabler: successfully hooked {0} PlaybackInfo route(s).", hooked);
                return true;
            }

            return false;
        }

        private void HookPlaybackResponseExecMap(object serviceController)
        {
            try
            {
                var execMapField = serviceController.GetType().GetField("execMap", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                var execMap = execMapField?.GetValue(serviceController) as IDictionary;
                if (execMap == null)
                {
                    return;
                }

                int wrapped = 0;
                foreach (DictionaryEntry entry in execMap)
                {
                    var key = entry.Key as string;
                    var serviceMethod = entry.Value;
                    if (string.IsNullOrEmpty(key) || serviceMethod == null)
                    {
                        continue;
                    }

                    if (key.IndexOf("GetPostedPlaybackInfo", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    var actionProp = serviceMethod.GetType().GetProperty("ServiceAction", BindingFlags.Public | BindingFlags.Instance);
                    if (actionProp == null || !actionProp.CanWrite)
                    {
                        continue;
                    }

                    var originalDelegate = actionProp.GetValue(serviceMethod) as Delegate;
                    if (originalDelegate == null || originalDelegate.Target is PlaybackResponseWrapper)
                    {
                        continue;
                    }

                    var wrapper = new PlaybackResponseWrapper(originalDelegate, _logger);
                    var invokeMethod = typeof(PlaybackResponseWrapper).GetMethod(nameof(PlaybackResponseWrapper.Invoke), BindingFlags.Public | BindingFlags.Instance);
                    var wrappedDelegate = Delegate.CreateDelegate(actionProp.PropertyType, wrapper, invokeMethod);
                    actionProp.SetValue(serviceMethod, wrappedDelegate);
                    wrapped++;

                    _logger.Info("LgDtsEnabler: wrapped ServiceMethod {0} for TrueHD AC3-fallback guard.", key);
                }

                if (wrapped == 0)
                {
                    _logger.Warn("LgDtsEnabler: GetPostedPlaybackInfo not found in execMap.");
                }
            }
            catch (Exception ex)
            {
                _logger.Error("LgDtsEnabler: error hooking execMap (non-fatal): {0}", ex.Message);
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            _cts.Dispose();
        }

        private sealed class PlaybackResponseWrapper
        {
            private readonly Func<object, object, object> _original;
            private readonly ILogger _logger;

            public PlaybackResponseWrapper(Delegate originalDelegate, ILogger logger)
            {
                _logger = logger;
                var invokeMethod = originalDelegate.GetType().GetMethod("Invoke");
                _original = (inst, req) => invokeMethod.Invoke(originalDelegate, new[] { inst, req });
            }

            public object Invoke(object instance, object request)
            {
                var result = _original(instance, request);

                try
                {
                    if (!(request is PlaybackInfoRequest playbackReq) || !playbackReq.IsPlayback)
                    {
                        return result;
                    }

                    var options = Plugin.Instance?.CurrentOptions;
                    if (options == null || !options.EnableTrueHd || !options.PreventTrueHdAc3Fallback)
                    {
                        return result;
                    }

                    var httpReq = (instance as IRequiresRequest)?.Request;
                    if (!LgDtsPlaybackRequestFilter.IsTargetLgDevice(httpReq, options))
                    {
                        return result;
                    }

                    if (result is Task<object> objTask)
                    {
                        return GuardTrueHdObjectTaskAsync(objTask, playbackReq);
                    }

                    if (result is Task<PlaybackInfoResponse> task)
                    {
                        return GuardTrueHdResponseAsync(task, playbackReq);
                    }

                    if (result is PlaybackInfoResponse directResp)
                    {
                        ApplyTrueHdGuard(directResp, playbackReq);
                        return directResp;
                    }
                }
                catch (Exception ex)
                {
                    _logger.Error("LgDtsEnabler: PlaybackResponseWrapper error (ignored): {0}", ex.Message);
                }

                return result;
            }

            private async Task<object> GuardTrueHdObjectTaskAsync(
                Task<object> innerTask,
                PlaybackInfoRequest playbackReq)
            {
                var obj = await innerTask.ConfigureAwait(false);
                try
                {
                    if (obj is PlaybackInfoResponse response)
                    {
                        ApplyTrueHdGuard(response, playbackReq);
                    }
                    else if (obj != null)
                    {
                        _logger.Info("LgDtsEnabler: PlaybackInfo result type was {0}", obj.GetType().FullName);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Error("LgDtsEnabler: ApplyTrueHdGuard error (ignored): {0}", ex.Message);
                }
                return obj;
            }

            private async Task<PlaybackInfoResponse> GuardTrueHdResponseAsync(
                Task<PlaybackInfoResponse> innerTask,
                PlaybackInfoRequest playbackReq)
            {
                var response = await innerTask.ConfigureAwait(false);
                try
                {
                    ApplyTrueHdGuard(response, playbackReq);
                }
                catch (Exception ex)
                {
                    _logger.Error("LgDtsEnabler: ApplyTrueHdGuard error (ignored): {0}", ex.Message);
                }
                return response;
            }

            private void ApplyTrueHdGuard(PlaybackInfoResponse response, PlaybackInfoRequest playbackReq)
            {
                if (response?.MediaSources == null)
                {
                    return;
                }

                foreach (var ms in response.MediaSources)
                {
                    if (ms == null || !ms.SupportsDirectPlay || ms.MediaStreams == null)
                    {
                        continue;
                    }

                    var audioStreams = ms.MediaStreams
                        .Where(s => s != null && s.Type == MediaStreamType.Audio)
                        .OrderBy(s => s.Index)
                        .ToList();

                    if (audioStreams.Count < 2)
                    {
                        continue;
                    }

                    var firstAudio = audioStreams[0];
                    int selectedIdx = playbackReq.AudioStreamIndex ?? ms.DefaultAudioStreamIndex ?? firstAudio.Index;

                    // Only apply when the user is playing the FIRST audio stream in the MKV and it is TrueHD/MLP
                    if (selectedIdx != firstAudio.Index)
                    {
                        continue;
                    }

                    var codec = (firstAudio.Codec ?? string.Empty).ToLowerInvariant();
                    if (codec != "truehd" && codec != "mlp")
                    {
                        continue;
                    }

                    int hiddenCount = audioStreams.Count - 1;
                    ms.MediaStreams = ms.MediaStreams
                        .Where(s => s == null || s.Type != MediaStreamType.Audio || s.Index == firstAudio.Index)
                        .ToList();
                    ms.DefaultAudioStreamIndex = firstAudio.Index;

                    _logger.Info(
                        "LgDtsEnabler: TrueHD AC3-fallback guard active for item {0} (kept TrueHD stream #{1}, hid {2} secondary audio stream(s) during playback)",
                        playbackReq.Id ?? "?",
                        firstAudio.Index,
                        hiddenCount);
                }
            }
        }
    }
}
