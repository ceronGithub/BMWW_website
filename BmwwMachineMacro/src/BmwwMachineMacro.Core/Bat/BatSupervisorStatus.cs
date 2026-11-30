using System;
using BmwwMachineMacro.Core.Shifts;

namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>
    /// A snapshot of the BAT process for the screen: its state, the shift, and the last problem.
    /// </summary>
    public sealed class BatSupervisorStatus
    {
        /// <summary>Creates the status.</summary>
        /// <param name="state">What the BAT process is doing.</param>
        /// <param name="currentShift">The shift that is running now; null between shifts.</param>
        /// <param name="problem">Why it is not running when it should; None when there is no problem.</param>
        /// <param name="problemDetail">Extra detail of the problem, for example the reason of a failed preparation; blank when none.</param>
        public BatSupervisorStatus(BatRunState state, ShiftPeriod currentShift, BatProblem problem, string problemDetail)
        {
            State = state;
            CurrentShift = currentShift;
            Problem = problem;
            ProblemDetail = problemDetail ?? string.Empty;
        }

        /// <summary>Gets what the BAT process is doing.</summary>
        public BatRunState State { get; }

        /// <summary>Gets the shift that is running now; null between shifts.</summary>
        public ShiftPeriod CurrentShift { get; }

        /// <summary>Gets why the BAT is not running when it should be.</summary>
        public BatProblem Problem { get; }

        /// <summary>Gets extra detail of the problem; blank when there is none.</summary>
        public string ProblemDetail { get; }
    }
}
