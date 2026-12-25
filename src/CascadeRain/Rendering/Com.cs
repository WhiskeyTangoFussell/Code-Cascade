using System.Runtime.CompilerServices;
using Windows.Win32;
using Windows.Win32.System.Com;

namespace CascadeRain.Rendering;

/// Minimal COM pointer helpers for CsWin32's unmanaged interface structs.
internal static unsafe class Com
{
    public static Guid* IID<T>() where T : unmanaged, IComIID =>
        (Guid*)Unsafe.AsPointer(ref Unsafe.AsRef(in T.Guid));

    public static T* Query<T>(void* source) where T : unmanaged, IComIID
    {
        T* result;
        ((IUnknown*)source)->QueryInterface(IID<T>(), (void**)&result).ThrowOnFailure();
        return result;
    }

    /// Releases and clears `pointer`; safe to call on null.
    public static void Release<T>(ref T* pointer) where T : unmanaged
    {
        if (pointer is null) return;
        ((IUnknown*)pointer)->Release();
        pointer = null;
    }
}
