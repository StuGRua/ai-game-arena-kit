using System;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;

// Unity 6 array return ABI; based on NINH-VR-Mod UnityWorkarounds (MIT, see ../LICENSE.NINH-VR-Mod).
internal static class NativeImage {
 [StructLayout(LayoutKind.Sequential)] struct Buffer { public IntPtr data; public int size; public int flags; }
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Encode(IntPtr texture,out Buffer result);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Free(IntPtr allocation);
 static readonly Encode encode=IL2CPP.ResolveICall<Encode>("UnityEngine.ImageConversion::EncodeToPNG_Injected");
 static readonly Free free=IL2CPP.ResolveICall<Free>("UnityEngine.Bindings.BindingsAllocator::FreeNativeOwnedMemory");
 public static byte[] EncodePng(Texture2D texture){
  encode(texture.m_CachedPtr,out var b);
  if(b.data==IntPtr.Zero || b.size<=0)throw new InvalidOperationException("PNG encoder returned no pixels");
  try{var bytes=new byte[b.size];Marshal.Copy(b.flags==3?Marshal.ReadIntPtr(b.data):b.data,bytes,0,b.size);return bytes;}
  finally{if(b.flags==3)free(b.data);}
 }
}
