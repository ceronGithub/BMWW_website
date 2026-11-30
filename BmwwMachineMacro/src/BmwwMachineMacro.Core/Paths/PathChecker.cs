using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BmwwMachineMacro.Core.Settings;
using BmwwMachineMacro.Core.Time;

namespace BmwwMachineMacro.Core.Paths
{
    /// <summary>
    /// Tests the five paths of the Settings screen: does the folder exist and can it be
    /// written to (spec A1, section 4). It never blocks the caller: the folder is probed
    /// on a background task, and a path that does not answer in time is Not connected.
    /// </summary>
    public sealed class PathChecker
    {
        private readonly IDirectoryProbe _probe;
        private readonly IClock _clock;
        private readonly TimeSpan _timeout;

        /// <summary>Creates the checker.</summary>
        /// <param name="probe">Looks at the folders.</param>
        /// <param name="clock">Gives the time of each check.</param>
        /// <param name="timeout">How long to wait for one path; the default is PathCheckerDefaults.TimeoutSeconds.</param>
        public PathChecker(IDirectoryProbe probe, IClock clock, TimeSpan? timeout = null)
        {
            if (probe == null)
            {
                throw new ArgumentNullException(nameof(probe));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            TimeSpan waitTime = timeout ?? TimeSpan.FromSeconds(PathCheckerDefaults.TimeoutSeconds);
            if (waitTime <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be greater than zero.");
            }

            _probe = probe;
            _clock = clock;
            _timeout = waitTime;
        }

        /// <summary>Tests one path.</summary>
        /// <param name="field">Which path it is.</param>
        /// <param name="path">The folder path, as typed.</param>
        /// <returns>The result of the test.</returns>
        public async Task<PathCheckResult> CheckAsync(SettingsField field, string path)
        {
            PathCheckReason reason = await FindReasonAsync(path).ConfigureAwait(false);
            return new PathCheckResult(field, reason, _clock.Now);
        }

        /// <summary>Tests the five paths at the same time.</summary>
        /// <param name="paths">The five paths.</param>
        /// <returns>Five results, in the order of the Settings screen.</returns>
        public async Task<IReadOnlyList<PathCheckResult>> CheckAllAsync(PathSettings paths)
        {
            if (paths == null)
            {
                throw new ArgumentNullException(nameof(paths));
            }

            Task<PathCheckResult>[] checks =
            {
                CheckAsync(SettingsField.ServerPath, paths.ServerPath),
                CheckAsync(SettingsField.DataSource1, paths.DataSource1),
                CheckAsync(SettingsField.DataSource2, paths.DataSource2),
                CheckAsync(SettingsField.DataSource3, paths.DataSource3),
                CheckAsync(SettingsField.SavingPath, paths.SavingPath)
            };

            return await Task.WhenAll(checks).ConfigureAwait(false);
        }

        private async Task<PathCheckReason> FindReasonAsync(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return PathCheckReason.Blank;
            }

            Task<PathCheckReason> probeTask = Task.Run(() => Probe(path));

            using (var cancelDelay = new CancellationTokenSource())
            {
                Task delayTask = Task.Delay(_timeout, cancelDelay.Token);
                Task finished = await Task.WhenAny(probeTask, delayTask).ConfigureAwait(false);

                if (finished != probeTask)
                {
                    return PathCheckReason.TimedOut;
                }

                cancelDelay.Cancel();
            }

            return await probeTask.ConfigureAwait(false);
        }

        private PathCheckReason Probe(string path)
        {
            if (!_probe.DirectoryExists(path))
            {
                return PathCheckReason.NotFound;
            }

            return _probe.CanWriteTo(path) ? PathCheckReason.Connected : PathCheckReason.NotWritable;
        }
    }
}
