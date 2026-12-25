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
        private volatile bool _isBeta;
        private volatile bool _hasFailed;
        private bool? _wantedBetas;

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

        /// <summary>The running version is a beta, as far as is known.</summary>
        public bool IsBeta => _isBeta;

        /// <summary>The other version is older than this one, because the person has left the betas.</summary>
        public bool GoesBack => _version is Version version && version < _current;

        /// <summary>The last look did not get to its end, for example without a connection, so nobody knows whether this is the newest version.</summary>
        public bool HasFailed => _hasFailed;

        /// <summary>See <see cref="AppPlace.ShouldMove"/>.</summary>
        public bool ShouldMove => _place.ShouldMove;

        public bool IsLooking => _isLooking == 1;

        /// <summary>Does nothing while another look is not over.</summary>
        /// <param name="wantsBetas">See <see cref="ReleasePage.FindAsync"/>.</param>
        public async Task LookAsync(bool? wantsBetas, CancellationToken token)
        {
            if (Interlocked.Exchange(ref _isLooking, 1) == 1) return;
            // What is ready belongs to the choice before, and must not be installed even when the page does not answer now.
            if (wantsBetas != _wantedBetas) Show(UpdateState.None, null);
            _wantedBetas = wantsBetas;
            try
            {
                var news = await _page.FindAsync(_current, _place.SystemName, wantsBetas, token).ConfigureAwait(false);
                _isBeta = news.CurrentIsBeta;
                _hasFailed = false;
                var update = news.Update;
                if (update == null)
                {
                    // The last update is in place, or the one that is ready is no longer wanted.
                    Show(UpdateState.None, null);
                    _place.Clear();
                    return;
                }
                if (_state == UpdateState.Ready && _version == update.Version) return;
                Show(UpdateState.None, null); // Another one that was ready is about to be removed.
                if (!_place.CanBeReplaced) _log("The Mac did not tell where the app really is.");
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
                _hasFailed = true;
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
