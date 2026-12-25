using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Commander.Services
{
    /// <summary>
    /// Keeps the app up to date by itself: finds a newer version, downloads and unpacks it while people play, and puts it in
    /// place once the app is closed. Without a connection nothing happens.
    /// </summary>
    public sealed class Updater
    {
        private readonly ReleasePage _page;
        private readonly AppPlace _place;
        private readonly Version _current;
        private readonly Action<string> _log;
        private int _isLooking;
        private volatile UpdateState _state;
        private volatile Version _version;
        private volatile float _progress;

        /// <param name="log">Gets what went wrong. Players are not bothered with it, because they can go on playing.</param>
        public Updater(ReleasePage page, AppPlace place, Version current, Action<string> log)
        {
            _page = page;
            _place = place;
            _current = current;
            _log = log;
        }

        public UpdateState State => _state;

        /// <summary>The new version, unless the state is None.</summary>
        public Version Version => _version;

        /// <summary>Of the download, from 0 to 1.</summary>
        public float Progress => _progress;

        /// <summary>Does nothing while another look is not over, or when the newest version is already here.</summary>
        public async Task LookAsync(CancellationToken token)
        {
            if (Interlocked.Exchange(ref _isLooking, 1) == 1) return;
            try
            {
                var update = await _page.FindAsync(_version ?? _current, _place.SystemName, token).ConfigureAwait(false);
                if (update == null)
                {
                    if (_state == UpdateState.None) _place.Clear(); // The last update is in place.
                    return;
                }
                if (!_place.CanBeReplaced || _place.FindFailed() == update.Version.ToString() || !Prepare())
                {
                    Show(UpdateState.ByHand, update.Version);
                    return;
                }
                _progress = 0;
                Show(UpdateState.Downloading, update.Version);
                await _page.DownloadAsync(update, _place.ZipFile, part => _progress = part, token).ConfigureAwait(false);
                await Task.Run(_place.Unpack, token).ConfigureAwait(false);
                Show(UpdateState.Ready, update.Version);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                Show(UpdateState.None, null);
            }
            catch (Exception e)
            {
                _log(e.InnerException == null ? e.Message : $"{e.Message} {e.InnerException.Message}");
                if (_state == UpdateState.Downloading) Show(UpdateState.None, null); // The next look tries it again.
            }
            finally
            {
                Interlocked.Exchange(ref _isLooking, 0);
            }
        }

        /// <summary>To be called when the app closes. Does nothing unless a new version is ready.</summary>
        /// <param name="restarts">Opens the new version right away.</param>
        public void Install(bool restarts)
        {
            if (_state != UpdateState.Ready) return;
            try
            {
                _place.StartInstalling(_version, restarts).Dispose();
            }
            catch (Exception e)
            {
                _log("The new version could not be installed. " + e.Message);
            }
        }

        /// <returns>False when nothing can be changed where the app lies.</returns>
        private bool Prepare()
        {
            try
            {
                _place.Prepare();
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                _log("The app cannot be changed where it is. " + e.Message);
                return false;
            }
        }

        private void Show(UpdateState state, Version version)
        {
            _version = version;
            _state = state;
        }
    }
}
