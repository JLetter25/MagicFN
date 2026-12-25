using System;
using System.Net.Http;
using System.Threading;
using Commander.Services;
using UnityEngine;

namespace Commander.Table3D
{
    // New versions of the app. In the editor there are none, because there the project itself is changed.
    public sealed partial class GameTable
    {
        /// <summary>In seconds, between two looks for a new version. GitHub answers 60 times per hour.</summary>
        private const float UpdateInterval = 600;

        /// <summary>In seconds. Sooner than this, the same answer would come again.</summary>
        private const float ShortestUpdateInterval = 60;

        private HttpClient _updateHttp;
        private CancellationTokenSource _updateEnd;
        private Updater _updater;
        private UpdateBar _updateBar;
        private float _lastUpdateLook = float.NegativeInfinity;
        private bool _restartsAfterUpdate;

        /// <summary>The choice between stable and beta versions that the last look was made with.</summary>
        private bool? _lookedForBetas;
        private bool _hasLooked;

        /// <summary>The button was pressed while updates are turned off. That counts for this once.</summary>
        private bool _askedForUpdate;

        private bool GetsUpdates => _local.UpdatesItself || _askedForUpdate;

        private void LoadUpdates()
        {
            var isMac = Application.platform == RuntimePlatform.OSXPlayer;
            if (!isMac && Application.platform != RuntimePlatform.WindowsPlayer) return;
            if (!Version.TryParse(Application.version, out var version) || !(AppPlace.Find(Application.dataPath, isMac) is AppPlace place)) return;
            _updateHttp = ServiceHttp.CreateClient();
            _updateEnd = new CancellationTokenSource();
            _updater = new Updater(new ReleasePage(_updateHttp), place, version, Debug.LogWarning);
            Application.quitting += InstallUpdate;
        }

        private void UnloadUpdates()
        {
            Application.quitting -= InstallUpdate;
            _updateEnd?.Cancel();
            _updateEnd?.Dispose();
            _updateEnd = null;
            _updateHttp?.Dispose();
            _updateHttp = null;
            _updater = null;
            _updateBar = null;
        }

        /// <summary>The menu shows it. Null when this app does not update itself.</summary>
        private UpdateBar CreateUpdateBar() => _updateBar = _updater == null ? null : new UpdateBar(_updater, () => CanContinue || _online.IsGameRunning, RestartForUpdate);

        private void TickUpdates()
        {
            if (_updater == null) return;
            if (_local.UpdatesItself) _askedForUpdate = false; // So turning them off afterwards counts again.
            LookForUpdate(IsUpdateWanted ? UpdateInterval : 0);
            if (_isAtTable) return;
            _updateBar.Show(IsUpdateWanted);
            _menu.ShowVersion(_updater.IsBeta, UpdateStatus, canLook: !_updater.IsLooking && (!IsUpdateWanted || _updater.State == UpdateState.None));
        }

        /// <summary>In a few words, next to the version. The bar tells more about a new one.</summary>
        private string UpdateStatus =>
            !GetsUpdates ? "Automatic updates are off"
            : !IsUpdateWanted || (_updater.IsLooking && _updater.State == UpdateState.None) ? "Checking for updates..."
            : _updater.State != UpdateState.None ? ""
            : _updater.HasFailed ? "Could not check for updates" : "Up to date";

        private void AskForUpdate()
        {
            _askedForUpdate = !_local.UpdatesItself;
            LookForUpdate(0);
        }

        /// <summary>What was found belongs to what is chosen in the settings now.</summary>
        private bool IsUpdateWanted => GetsUpdates && _hasLooked && _lookedForBetas == _local.GetsBetas;

        /// <param name="interval">How long ago the last look has to be, in seconds.</param>
        private void LookForUpdate(float interval)
        {
            if (_updater == null || !GetsUpdates || _updater.IsLooking || Time.realtimeSinceStartup - _lastUpdateLook < interval) return;
            _lastUpdateLook = Time.realtimeSinceStartup;
            _hasLooked = true;
            _lookedForBetas = _local.GetsBetas;
            _ = _updater.LookAsync(_lookedForBetas, _updateEnd.Token);
        }

        private void RestartForUpdate()
        {
            _restartsAfterUpdate = true;
            _askedToQuitAt = Time.realtimeSinceStartup; // The button has asked already.
            Application.Quit();
        }

        private void InstallUpdate()
        {
            if (IsUpdateWanted) _updater.Install(_restartsAfterUpdate);
        }
    }
}
