using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Kadr.Core
{
    /// <summary>
    /// JPEG through WIC directly. WPF's JpegBitmapEncoder always halves the colour resolution (4:2:0), which smears
    /// coloured text and thin lines on screenshots even at quality 100; here colour can be kept in full (4:4:4).
    /// </summary>
    public static class Jpeg
    {
        /// <summary>Settings.JpegQuality levels.</summary>
        public static byte[] Encode(PixelImage img, int level) => level switch
        {
            0 => Encode(img, 1.0f, fullColor: true),
            1 => Encode(img, 0.92f, fullColor: true),
            _ => Encode(img, 0.80f, fullColor: false),
        };

        /// <summary>Transparent images are flattened onto white: JPEG has no transparency.</summary>
        public static byte[] Encode(PixelImage img, float quality, bool fullColor)
        {
            int w = img.Width, h = img.Height, stride = (w * 3 + 3) & ~3;
            var bgr = new byte[stride * h];
            var src = img.Pixels;
            for (int y = 0; y < h; y++)
            {
                int i = y * w * 4, o = y * stride;
                for (int x = 0; x < w; x++, i += 4, o += 3)
                {
                    int white = 255 - src[i + 3];
                    bgr[o] = (byte)(src[i] + white);
                    bgr[o + 1] = (byte)(src[i + 1] + white);
                    bgr[o + 2] = (byte)(src[i + 2] + white);
                }
            }

            object factoryObj = null, encObj = null, frameObj = null, bagObj = null;
            IStream stream = null;
            try
            {
                factoryObj = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("CACAF262-9370-4615-A13B-9F5539DA4C0A"), true));
                var factory = (IWICImagingFactory)factoryObj;
                var container = new Guid("19e4a5aa-5662-4fc5-a0c0-1758028e1057");
                factory.CreateEncoder(ref container, IntPtr.Zero, out var enc);
                encObj = enc;
                stream = SHCreateMemStream(IntPtr.Zero, 0) ?? throw new OutOfMemoryException();
                enc.Initialize(stream, 2 /* WICBitmapEncoderNoCache */);
                enc.CreateNewFrame(out var frame, out var bag);
                frameObj = frame; bagObj = bag;
                Set(bag, "ImageQuality", VarEnum.VT_R4, quality);
                Set(bag, "JpegYCrCbSubsampling", VarEnum.VT_UI1, (byte)(fullColor ? 3 : 1));
                frame.Initialize(bag);
                frame.SetSize((uint)w, (uint)h);
                frame.SetResolution(96 * img.Scale, 96 * img.Scale);
                var format = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc90c"); // 24bppBGR
                frame.SetPixelFormat(ref format);
                frame.WritePixels((uint)h, (uint)stride, (uint)bgr.Length, bgr);
                frame.Commit();
                enc.Commit();

                stream.Stat(out var st, 1);
                var bytes = new byte[st.cbSize];
                stream.Seek(0, 0, IntPtr.Zero);
                stream.Read(bytes, bytes.Length, IntPtr.Zero);
                return bytes;
            }
            finally
            {
                foreach (var o in new[] { bagObj, frameObj, encObj, stream, factoryObj })
                    if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);
            }
        }

        static void Set(IPropertyBag2 bag, string name, VarEnum type, object value)
        {
            var p = new PROPBAG2 { vt = (ushort)type, pstrName = name };
            bag.Write(1, ref p, ref value);
        }

        [DllImport("shlwapi.dll")] static extern IStream SHCreateMemStream(IntPtr init, uint size);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROPBAG2
        {
            public uint dwType;
            public ushort vt, cfType;
            public uint dwHint;
            [MarshalAs(UnmanagedType.LPWStr)] public string pstrName;
            public Guid clsid;
        }

        [ComImport, Guid("22F55882-280B-11d0-A8A9-00A0C90C2004"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyBag2
        {
            void Read();
            void Write(uint count, ref PROPBAG2 prop, [MarshalAs(UnmanagedType.Struct)] ref object value);
        }

        [ComImport, Guid("EC5EC8A9-C395-4314-9C77-54D7A935FF70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IWICImagingFactory
        {
            void CreateDecoderFromFilename();
            void CreateDecoderFromStream();
            void CreateDecoderFromFileHandle();
            void CreateComponentInfo();
            void CreateDecoder();
            void CreateEncoder(ref Guid container, IntPtr vendor, out IWICBitmapEncoder encoder);
        }

        [ComImport, Guid("00000103-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IWICBitmapEncoder
        {
            void Initialize(IStream stream, int cacheOption);
            void GetContainerFormat();
            void GetEncoderInfo();
            void SetColorContexts();
            void SetPalette();
            void SetThumbnail();
            void SetPreview();
            void CreateNewFrame(out IWICBitmapFrameEncode frame, out IPropertyBag2 options);
            void Commit();
        }

        [ComImport, Guid("00000105-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IWICBitmapFrameEncode
        {
            void Initialize(IPropertyBag2 options);
            void SetSize(uint width, uint height);
            void SetResolution(double dpiX, double dpiY);
            void SetPixelFormat(ref Guid format);
            void SetColorContexts();
            void SetPalette();
            void SetThumbnail();
            void WritePixels(uint lines, uint stride, uint size, [In, MarshalAs(UnmanagedType.LPArray)] byte[] pixels);
            void WriteSource();
            void Commit();
        }
    }
}
