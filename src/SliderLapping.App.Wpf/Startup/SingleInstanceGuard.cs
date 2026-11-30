// FILE     : SingleInstanceGuard.cs
// PURPOSE  : Tinitiyak na isang instance lang ng app ang tumatakbo (named mutex).
// DEPENDS  : System.Threading.Mutex
// VERSION  : v1 | 2026-12-01 | T00 initial
using System;
using System.Threading;

namespace SliderLapping.App.Wpf.Startup
{
    /// <summary>Humahawak ng named mutex habang buhay ang app.</summary>
    /// <remarks>
    /// Used by: App.OnStartup, App.OnExit.
    /// Uses: System.Threading.Mutex.
    /// </remarks>
    public sealed class SingleInstanceGuard : IDisposable
    {
        // Ang mutex. Para sa: pagkilala kung may ibang instance. Ginagamit sa: constructor, Dispose
        private readonly Mutex _mutex;

        // Kung sa instance na ito napunta ang mutex. Para sa: pagpapasya kung ilalabas ang mutex. Ginagamit sa: IsFirstInstance, Dispose
        private readonly bool _ownsMutex;

        /// <summary>Sinusubukang kunin ang mutex.</summary>
        /// <param name="mutexName">Pangalan ng mutex; hindi blangko.</param>
        /// <remarks>Called by: App.OnStartup. Calls: System.Threading.Mutex.</remarks>
        public SingleInstanceGuard(string mutexName)
        {
            _mutex = new Mutex(true, mutexName, out bool createdNew);
            _ownsMutex = createdNew;
        }

        // True kung ito ang unang instance. Para sa: pagpapasya kung itutuloy o isasara ang app. Ginagamit sa: App.OnStartup
        public bool IsFirstInstance => _ownsMutex;

        /// <summary>Inilalabas ang mutex (sa parehong thread na kumuha nito: UI thread).</summary>
        /// <remarks>Called by: App.OnExit. Calls: Mutex.ReleaseMutex, Mutex.Dispose.</remarks>
        public void Dispose()
        {
            if (_ownsMutex)
            {
                _mutex.ReleaseMutex();
            }

            _mutex.Dispose();
        }
    }
}
