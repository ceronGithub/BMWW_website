// FILE     : FolderAccess.cs
// PURPOSE  : Anong access ang kailangan sa isang folder: basa lang o masusulatan.
// DEPENDS  : Wala.
// VERSION  : v1 | 2026-12-01 | T01 initial
namespace SliderLapping.Core.Settings
{
    /// <summary>Uri ng access na kailangang tingnan sa folder.</summary>
    public enum FolderAccess
    {
        /// <summary>Babasahin lang ang folder (data source); walang isusulat.</summary>
        ReadOnly,

        /// <summary>Susulatan ang folder (server, saving, send-to).</summary>
        Writable
    }
}
