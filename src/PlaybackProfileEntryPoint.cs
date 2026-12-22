using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Net;
using MediaBrowser.Controller.Plugins;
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
            _logger.Info("LgDtsEnabler starting: hooking PlaybackInfo RestPath filters...");
            if (!TryHookRestPaths())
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

                        if (TryHookRestPaths())
                        {
                            return;
                        }
                    }

                    _logger.Warn("LgDtsEnabler: could not locate PlaybackInfo RestPaths after 15 attempts.");
                });
            }
        }

        private bool TryHookRestPaths()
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
            catch (Exception ex)
            {
                _logger.Error("LgDtsEnabler: error while hooking RestPaths: {0}", ex.ToString());
                return false;
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            _cts.Dispose();
        }
    }
}
