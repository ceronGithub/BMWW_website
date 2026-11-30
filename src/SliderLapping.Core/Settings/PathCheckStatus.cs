// FILE     : PathCheckStatus.cs
// PURPOSE  : Resulta ng pagsusuri sa isang path. Walang text dito; ang App ang pipili ng mensahe.
// DEPENDS  : Wala.
// VERSION  : v1 | 2026-12-01 | T01 initial
namespace SliderLapping.Core.Settings
{
    /// <summary>Resulta ng pagsusuri ng isang folder path.</summary>
    public enum PathCheckStatus
    {
        /// <summary>Umiiral at pasado sa kailangang access.</summary>
        Valid,

        /// <summary>Blangko ang path.</summary>
        Empty,

        /// <summary>Hindi buong path (relative), may bawal na karakter, o masyadong mahaba.</summary>
        InvalidFormat,

        /// <summary>Walang ganitong folder, o hindi maabot (hal. naputol ang network).</summary>
        NotFound,

        /// <summary>Umiiral pero hindi mababasa.</summary>
        NotReadable,

        /// <summary>Umiiral pero hindi masusulatan.</summary>
        NotWritable
    }
}
