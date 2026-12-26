using System;
using System.Runtime.InteropServices;
using System.Windows;
using Windows.Win32;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.System.WinRT;
using Windows.Win32.System.WinRT.Direct3D11;
using Windows.Win32.System.WinRT.Graphics.Capture;

namespace Kadr.Record
{
    /// <summary>
    /// Live picture of one monitor through Windows.Graphics.Capture. The few WinRT calls it takes go straight to the
    /// interfaces: the official projection would add some twenty megabytes to the program for them.
    /// </summary>
    unsafe sealed class ScreenSource : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct SizeInt32 { public int Width, Height; }

        // ids and method order as in C:\Windows\System32\WinMetadata\Windows.Graphics.winmd; methods start at slot 6
        static Guid ItemId = new("79c3f95b-31f7-4ec2-a464-632ef5d30760");
        static Guid PoolStatics2Id = new("589b103f-6bbc-5df5-a991-02e28b3b66d5");
        static Guid Session2Id = new("2c39ae40-7d2e-5044-804e-8b6799d4cf9e");
        static Guid Session3Id = new("f2cdd966-22ae-5ea1-9596-3a289344c3be");
        static Guid DeviceId = new("a37624ab-8d5f-4650-9d3e-9eae3d9bc670");
        static Guid ClosableId = new("30d5a829-7fa4-4026-83bb-d75bae4ea99e");
        const int Bgra8 = 87, Buffers = 3;

        void* _item, _device, _pool, _session;
        SizeInt32 _size;

        static void** Vtbl(void* o) => *(void***)o;
        static void Check(int hr) => Marshal.ThrowExceptionForHR(hr);

        static void* Query(void* o, ref Guid id)
        {
            fixed (Guid* g = &id)
            {
                void* r = null;
                return ((delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)Vtbl(o)[0])(o, g, &r) >= 0 ? r : null;
            }
        }

        static void Free(ref void* o)
        {
            if (o != null) ((delegate* unmanaged[Stdcall]<void*, uint>)Vtbl(o)[2])(o);
            o = null;
        }

        static void CloseAndFree(ref void* o)
        {
            if (o == null) return;
            void* c = Query(o, ref ClosableId);
            if (c != null) ((delegate* unmanaged[Stdcall]<void*, int>)Vtbl(c)[6])(c);
            Free(ref c);
            Free(ref o);
        }

        static void* Factory(string name, Guid id)
        {
            PInvoke.WindowsCreateString(name, (uint)name.Length, out var s).ThrowOnFailure();
            using (s)
            {
                void* f;
                PInvoke.RoGetActivationFactory((HSTRING)s.DangerousGetHandle(), &id, &f).ThrowOnFailure();
                return f;
            }
        }

        public ScreenSource(ID3D11Device* device, IntPtr monitor, bool cursor)
        {
            try
            {
                void* interop = Factory("Windows.Graphics.Capture.GraphicsCaptureItem", typeof(IGraphicsCaptureItemInterop).GUID);
                try
                {
                    void* item;
                    var id = ItemId;
                    ((IGraphicsCaptureItemInterop*)interop)->CreateForMonitor((HMONITOR)monitor, &id, &item);
                    _item = item;
                }
                finally { Free(ref interop); }

                SizeInt32 size;
                Check(((delegate* unmanaged[Stdcall]<void*, SizeInt32*, int>)Vtbl(_item)[7])(_item, &size));
                _size = size;

                device->QueryInterface<IDXGIDevice>(out var dxgi).ThrowOnFailure();
                IInspectable* d;
                var hr = PInvoke.CreateDirect3D11DeviceFromDXGIDevice(dxgi, &d);
                dxgi->Release();
                hr.ThrowOnFailure();
                void* inspectable = d;
                _device = Query(inspectable, ref DeviceId);
                Free(ref inspectable);

                void* statics = Factory("Windows.Graphics.Capture.Direct3D11CaptureFramePool", PoolStatics2Id);
                try
                {
                    void* pool;
                    Check(((delegate* unmanaged[Stdcall]<void*, void*, int, int, SizeInt32, void**, int>)Vtbl(statics)[6])(statics, _device, Bgra8, Buffers, _size, &pool));
                    _pool = pool;
                }
                finally { Free(ref statics); }

                void* session;
                Check(((delegate* unmanaged[Stdcall]<void*, void*, void**, int>)Vtbl(_pool)[10])(_pool, _item, &session));
                _session = session;

                void* s2 = Query(_session, ref Session2Id);   // Windows 10 2004 and newer
                if (s2 != null) ((delegate* unmanaged[Stdcall]<void*, byte, int>)Vtbl(s2)[7])(s2, cursor ? (byte)1 : (byte)0);
                Free(ref s2);
                void* s3 = Query(_session, ref Session3Id);   // Windows 11: no yellow outline around the screen
                if (s3 != null) ((delegate* unmanaged[Stdcall]<void*, byte, int>)Vtbl(s3)[7])(s3, 0);
                Free(ref s3);

                Check(((delegate* unmanaged[Stdcall]<void*, int>)Vtbl(_session)[6])(_session));
            }
            catch { Dispose(); throw; }
        }

        /// <summary>
        /// Copy the newest picture's <paramref name="area"/> (monitor pixels) into <paramref name="target"/>.
        /// False when nothing on the screen has changed since the last call.
        /// </summary>
        public bool CopyNewest(ID3D11DeviceContext* context, ID3D11Texture2D* target, Int32Rect area)
        {
            void* newest = null;
            while (true)
            {
                void* f = null;
                Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)Vtbl(_pool)[7])(_pool, &f));
                if (f == null) break;
                CloseAndFree(ref newest);
                newest = f;
            }
            if (newest == null) return false;
            try
            {
                SizeInt32 now;
                Check(((delegate* unmanaged[Stdcall]<void*, SizeInt32*, int>)Vtbl(newest)[8])(newest, &now));

                void* surface;
                Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)Vtbl(newest)[6])(newest, &surface));
                var accessId = typeof(IDirect3DDxgiInterfaceAccess).GUID;
                void* access = Query(surface, ref accessId);
                Free(ref surface);
                try
                {
                    ((IDirect3DDxgiInterfaceAccess*)access)->GetInterface(out ID3D11Texture2D* picture);
                    var box = new D3D11_BOX
                    {
                        left = (uint)area.X, top = (uint)area.Y, front = 0, back = 1,
                        right = (uint)Math.Min(area.X + area.Width, Math.Min(now.Width, _size.Width)),
                        bottom = (uint)Math.Min(area.Y + area.Height, Math.Min(now.Height, _size.Height)),
                    };
                    if (box.right > box.left && box.bottom > box.top)
                        context->CopySubresourceRegion((ID3D11Resource*)target, 0, 0, 0, 0, (ID3D11Resource*)picture, 0, &box);
                    picture->Release();
                }
                finally { Free(ref access); }

                if (now.Width != _size.Width || now.Height != _size.Height)
                {
                    // the resolution changed: the next pictures come at the new size
                    _size = now;
                    Check(((delegate* unmanaged[Stdcall]<void*, void*, int, int, SizeInt32, int>)Vtbl(_pool)[6])(_pool, _device, Bgra8, Buffers, now));
                }
                return true;
            }
            finally { CloseAndFree(ref newest); }
        }

        public void Dispose()
        {
            CloseAndFree(ref _session);
            CloseAndFree(ref _pool);
            Free(ref _device);
            Free(ref _item);
        }
    }
}
