using System.Threading.Tasks;
using BmwwMachineMacro.Core.Shifts;

namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>
    /// Gets everything ready before the BAT starts, on every Start, manual or automatic
    /// (spec A1, sections 4, 6, 7 and 8): checks the settings and the five paths, makes the
    /// shift folder, and writes settings.ini. The real one is built together with the
    /// Settings screen, because the settings come from there.
    /// </summary>
    public interface IBatStartPreparer
    {
        /// <summary>Gets everything ready.</summary>
        /// <param name="shift">The shift that is starting; null when the user starts it outside any shift.</param>
        /// <returns>What to start, or why it is not ready. It does not throw for a problem the user can fix.</returns>
        Task<BatPreparationResult> PrepareAsync(ShiftPeriod shift);
    }
}
