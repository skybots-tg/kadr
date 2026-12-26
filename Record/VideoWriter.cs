using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.Dxgi.Common;
using Windows.Win32.Media.MediaFoundation;

namespace Kadr.Record
{
    /// <summary>
    /// An MP4 with H.264 and AAC: the pair every player, messenger and video editor opens. The graphics card converts
    /// and encodes, so the picture never travels through the processor; without a suitable card Windows' own encoder steps in.
    /// </summary>
    unsafe sealed class VideoWriter : IDisposable
    {
        public const int SoundRate = 48000;
        public const long Second = 10_000_000; // Media Foundation time

        // encoder settings from codecapi.h, which the metadata leaves out
        static readonly Guid EncCommonRateControlMode = new("1c0608e9-370c-4710-8a58-cb6181c42423");
        static readonly Guid EncCommonMeanBitRate = new("f7222374-2144-4815-b550-a37f8e12ee52");
        static readonly Guid EncCommonMaxBitRate = new("9651eae4-39b9-4ebf-85ef-d7f444ec7465");
        static readonly Guid EncMPVGOPSize = new("95f31b26-95a4-41aa-9303-246a7fc6eef1");

        ID3D11Device* _device;
        ID3D11DeviceContext* _context;
        ID3D11VideoDevice* _videoDevice;
        ID3D11VideoContext1* _videoContext;
        ID3D11VideoProcessorEnumerator* _formats;
        ID3D11VideoProcessor* _converter;
        ID3D11Texture2D* _picture;
        ID3D11VideoProcessorInputView* _pictureView;
        IMFDXGIDeviceManager* _manager;
        IMFVideoSampleAllocatorEx* _samples;
        IMFSinkWriter* _writer;
        readonly Dictionary<(IntPtr, uint), IntPtr> _outputs = new();
        uint _videoStream, _soundStream;
        bool _begun, _finished;

        public readonly int Width, Height, OutWidth, OutHeight, Fps;
        public readonly bool Hardware;

        public ID3D11Device* Device => _device;
        public ID3D11DeviceContext* Context => _context;
        /// <summary>The part of the screen being filmed, BGRA.</summary>
        public ID3D11Texture2D* Picture => _picture;

        /// <summary>The frame size for a region: even, and no bigger than an H.264 encoder takes.</summary>
        public static (int w, int h) FrameSize(int w, int h)
        {
            const double MaxW = 4096, MaxH = 2304;
            double k = Math.Min(1, Math.Min(MaxW / w, MaxH / h));
            return (Math.Max(2, (int)Math.Round(w * k) & ~1), Math.Max(2, (int)Math.Round(h * k) & ~1));
        }

        public VideoWriter(string path, int w, int h, int fps, int quality, bool sound, bool hardware)
        {
            Width = w; Height = h; Fps = fps; Hardware = hardware;
            (OutWidth, OutHeight) = FrameSize(w, h);
            try
            {
                CreateDevice(hardware ? D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE : default);
                CreateConverter();
                CreateWriter(path, quality, sound);
            }
            catch { Dispose(); throw; }
        }

        void CreateDevice(D3D_DRIVER_TYPE type)
        {
            HRESULT Make(D3D_DRIVER_TYPE t)
            {
                ID3D11Device* d; ID3D11DeviceContext* c;
                var hr = PInvoke.D3D11CreateDevice(null, t, default, D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT | D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_VIDEO_SUPPORT,
                    null, 0, PInvoke.D3D11_SDK_VERSION, &d, null, &c);
                _device = d; _context = c;
                return hr;
            }
            var hr = Make(D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE);
            if (hr.Failed && type != D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE) hr = Make(D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP);
            hr.ThrowOnFailure();

            // the encoder works on the same device from its own threads
            _device->QueryInterface<ID3D11Multithread>(out var mt).ThrowOnFailure();
            mt->SetMultithreadProtected(true);
            mt->Release();

            uint token; IMFDXGIDeviceManager* m;
            PInvoke.MFCreateDXGIDeviceManager(&token, &m).ThrowOnFailure();
            _manager = m;
            _manager->ResetDevice((Windows.Win32.System.Com.IUnknown*)_device, token);
        }

        void CreateConverter()
        {
            var td = new D3D11_TEXTURE2D_DESC
            {
                Width = (uint)Width, Height = (uint)Height, MipLevels = 1, ArraySize = 1, Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC { Count = 1 }, Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT, BindFlags = D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET,
            };
            ID3D11Texture2D* t;
            _device->CreateTexture2D(&td, null, &t);
            _picture = t;

            _device->QueryInterface<ID3D11VideoDevice>(out _videoDevice).ThrowOnFailure();
            _context->QueryInterface<ID3D11VideoContext1>(out _videoContext).ThrowOnFailure();

            var rate = new DXGI_RATIONAL { Numerator = (uint)Fps, Denominator = 1 };
            var cd = new D3D11_VIDEO_PROCESSOR_CONTENT_DESC
            {
                InputFrameFormat = D3D11_VIDEO_FRAME_FORMAT.D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE, InputFrameRate = rate, OutputFrameRate = rate,
                InputWidth = (uint)Width, InputHeight = (uint)Height, OutputWidth = (uint)OutWidth, OutputHeight = (uint)OutHeight,
                Usage = D3D11_VIDEO_USAGE.D3D11_VIDEO_USAGE_OPTIMAL_QUALITY,
            };
            ID3D11VideoProcessorEnumerator* e; ID3D11VideoProcessor* p; ID3D11VideoProcessorInputView* v;
            _videoDevice->CreateVideoProcessorEnumerator(&cd, &e);
            _formats = e;
            _videoDevice->CreateVideoProcessor(e, 0, &p);
            _converter = p;
            var ivd = new D3D11_VIDEO_PROCESSOR_INPUT_VIEW_DESC { ViewDimension = D3D11_VPIV_DIMENSION.D3D11_VPIV_DIMENSION_TEXTURE2D };
            _videoDevice->CreateVideoProcessorInputView((ID3D11Resource*)_picture, e, &ivd, &v);
            _pictureView = v;

            // exact colours: sRGB in, BT.709 out, and none of the driver's "enhancements"
            _videoContext->VideoProcessorSetStreamFrameFormat(p, 0, D3D11_VIDEO_FRAME_FORMAT.D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE);
            _videoContext->VideoProcessorSetStreamAutoProcessingMode(p, 0, false);
            _videoContext->VideoProcessorSetStreamColorSpace1(p, 0, DXGI_COLOR_SPACE_TYPE.DXGI_COLOR_SPACE_RGB_FULL_G22_NONE_P709);
            _videoContext->VideoProcessorSetOutputColorSpace1(p, DXGI_COLOR_SPACE_TYPE.DXGI_COLOR_SPACE_YCBCR_STUDIO_G22_LEFT_P709);
        }

        static ulong Pack(int hi, int lo) => (ulong)(uint)hi << 32 | (uint)lo;

        static IMFMediaType* NewType()
        {
            IMFMediaType* t;
            PInvoke.MFCreateMediaType(&t).ThrowOnFailure();
            return t;
        }

        static IMFAttributes* NewAttributes()
        {
            IMFAttributes* a;
            PInvoke.MFCreateAttributes(&a, 4).ThrowOnFailure();
            return a;
        }

        IMFMediaType* VideoType(in Guid format)
        {
            var t = NewType();
            t->SetGUID(PInvoke.MF_MT_MAJOR_TYPE, PInvoke.MFMediaType_Video);
            t->SetGUID(PInvoke.MF_MT_SUBTYPE, format);
            t->SetUINT64(PInvoke.MF_MT_FRAME_SIZE, Pack(OutWidth, OutHeight));
            t->SetUINT64(PInvoke.MF_MT_FRAME_RATE, Pack(Fps, 1));
            t->SetUINT64(PInvoke.MF_MT_PIXEL_ASPECT_RATIO, Pack(1, 1));
            t->SetUINT32(PInvoke.MF_MT_INTERLACE_MODE, (uint)MFVideoInterlaceMode.MFVideoInterlace_Progressive);
            // written into the file, so players don't have to guess how to turn it back into colours
            t->SetUINT32(PInvoke.MF_MT_VIDEO_PRIMARIES, (uint)MFVideoPrimaries.MFVideoPrimaries_BT709);
            t->SetUINT32(PInvoke.MF_MT_TRANSFER_FUNCTION, (uint)MFVideoTransferFunction.MFVideoTransFunc_709);
            t->SetUINT32(PInvoke.MF_MT_YUV_MATRIX, (uint)MFVideoTransferMatrix.MFVideoTransferMatrix_BT709);
            t->SetUINT32(PInvoke.MF_MT_VIDEO_NOMINAL_RANGE, (uint)MFNominalRange.MFNominalRange_16_235);
            return t;
        }

        /// <summary>Average the encoder may aim for. A still screen takes a small part of it.</summary>
        public static int BitRate(int w, int h, int fps, int quality)
        {
            double perPixel = quality switch { 0 => 0.20, 1 => 0.10, _ => 0.045 };
            double rate = w * h * perPixel * Math.Pow(fps / 30.0, 0.6) * 30;
            return (int)Math.Clamp(rate, 1_000_000, 120_000_000);
        }

        void CreateWriter(string path, int quality, bool sound)
        {
            IMFSinkWriter* w;
            var a = NewAttributes();
            try
            {
                a->SetUINT32(PInvoke.MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, Hardware ? 1u : 0u);
                if (Hardware) a->SetUnknown(PInvoke.MF_SINK_WRITER_D3D_MANAGER, (Windows.Win32.System.Com.IUnknown*)_manager);
                PInvoke.MFCreateSinkWriterFromURL(path, null, a, &w).ThrowOnFailure();
                _writer = w;
            }
            finally { a->Release(); }

            int rate = BitRate(OutWidth, OutHeight, Fps, quality);
            var output = VideoType(PInvoke.MFVideoFormat_H264);
            var input = VideoType(PInvoke.MFVideoFormat_NV12);
            var how = NewAttributes();
            try
            {
                output->SetUINT32(PInvoke.MF_MT_AVG_BITRATE, (uint)rate);
                output->SetUINT32(PInvoke.MF_MT_MPEG2_PROFILE, (uint)eAVEncH264VProfile.eAVEncH264VProfile_High);
                _writer->AddStream(output, out _videoStream);

                how->SetUINT32(EncCommonRateControlMode, (uint)eAVEncCommonRateControlMode.eAVEncCommonRateControlMode_PeakConstrainedVBR);
                how->SetUINT32(EncCommonMeanBitRate, (uint)rate);
                how->SetUINT32(EncCommonMaxBitRate, (uint)Math.Min(rate * 2L, 200_000_000));
                how->SetUINT32(EncMPVGOPSize, (uint)Fps * 4); // a key frame every four seconds: still quick to rewind, and a still screen takes little space
                _writer->SetInputMediaType(_videoStream, input, how);

                IMFVideoSampleAllocatorEx* s;
                var id = typeof(IMFVideoSampleAllocatorEx).GUID;
                PInvoke.MFCreateVideoSampleAllocatorEx(&id, (void**)&s).ThrowOnFailure();
                _samples = s;
                _samples->SetDirectXManager((Windows.Win32.System.Com.IUnknown*)_manager);
                var bind = NewAttributes();
                try
                {
                    bind->SetUINT32(PInvoke.MF_SA_D3D11_BINDFLAGS, (uint)D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET);
                    _samples->InitializeSampleAllocatorEx(4, 24, bind, input);
                }
                finally { bind->Release(); }
            }
            finally { how->Release(); input->Release(); output->Release(); }

            if (sound) AddSound();
            _writer->BeginWriting();
            _begun = true;
        }

        void AddSound()
        {
            var output = NewType();
            var input = NewType();
            try
            {
                foreach (var t in new[] { (IntPtr)output, (IntPtr)input })
                {
                    var type = (IMFMediaType*)t;
                    type->SetGUID(PInvoke.MF_MT_MAJOR_TYPE, PInvoke.MFMediaType_Audio);
                    type->SetUINT32(PInvoke.MF_MT_AUDIO_SAMPLES_PER_SECOND, SoundRate);
                    type->SetUINT32(PInvoke.MF_MT_AUDIO_NUM_CHANNELS, 2);
                    type->SetUINT32(PInvoke.MF_MT_AUDIO_BITS_PER_SAMPLE, 16);
                }
                output->SetGUID(PInvoke.MF_MT_SUBTYPE, PInvoke.MFAudioFormat_AAC);
                output->SetUINT32(PInvoke.MF_MT_AUDIO_AVG_BYTES_PER_SECOND, 24000); // 192 kbit/s, the most Windows' encoder offers
                input->SetGUID(PInvoke.MF_MT_SUBTYPE, PInvoke.MFAudioFormat_PCM);
                input->SetUINT32(PInvoke.MF_MT_AUDIO_BLOCK_ALIGNMENT, 4);
                input->SetUINT32(PInvoke.MF_MT_AUDIO_AVG_BYTES_PER_SECOND, SoundRate * 4);
                _writer->AddStream(output, out _soundStream);
                _writer->SetInputMediaType(_soundStream, input, null);
            }
            finally { input->Release(); output->Release(); }
        }

        // ------------------------------------------------------------------ writing

        const int NoFreeSample = unchecked((int)0xC00D4A3E); // MF_E_SAMPLEALLOCATOR_EMPTY

        IMFSample* FreeSample()
        {
            for (int i = 0; ; i++)
            {
                try { IMFSample* s; _samples->AllocateSample(&s); return s; }
                catch (COMException ex) when (ex.HResult == NoFreeSample && i < 400) { Thread.Sleep(5); } // the encoder is behind: wait for it
            }
        }

        /// <summary>Send <see cref="Picture"/> as the frame with this number.</summary>
        public void WriteFrame(long number)
        {
            var sample = FreeSample();
            try
            {
                IMFMediaBuffer* buffer;
                sample->GetBufferByIndex(0, &buffer);
                try
                {
                    Convert(buffer);
                    uint length;
                    buffer->GetMaxLength(&length);
                    buffer->SetCurrentLength(length);
                }
                finally { buffer->Release(); }
                long at = number * Second / Fps;
                sample->SetSampleTime(at);
                sample->SetSampleDuration((number + 1) * Second / Fps - at);
                _writer->WriteSample(_videoStream, sample);
            }
            finally { sample->Release(); }
        }

        void Convert(IMFMediaBuffer* buffer)
        {
            buffer->QueryInterface<IMFDXGIBuffer>(out var onCard).ThrowOnFailure();
            ID3D11Texture2D* texture; uint index;
            try { onCard->GetResource(out texture); onCard->GetSubresourceIndex(out index); }
            finally { onCard->Release(); }
            try
            {
                if (!_outputs.TryGetValue(((IntPtr)texture, index), out var view))
                {
                    var d = new D3D11_VIDEO_PROCESSOR_OUTPUT_VIEW_DESC { ViewDimension = D3D11_VPOV_DIMENSION.D3D11_VPOV_DIMENSION_TEXTURE2D };
                    D3D11_TEXTURE2D_DESC td;
                    texture->GetDesc(&td);
                    if (td.ArraySize > 1)
                    {
                        d.ViewDimension = D3D11_VPOV_DIMENSION.D3D11_VPOV_DIMENSION_TEXTURE2DARRAY;
                        d.Anonymous.Texture2DArray = new D3D11_TEX2D_ARRAY_VPOV { FirstArraySlice = index, ArraySize = 1 };
                    }
                    ID3D11VideoProcessorOutputView* v;
                    _videoDevice->CreateVideoProcessorOutputView((ID3D11Resource*)texture, _formats, &d, &v);
                    _outputs[((IntPtr)texture, index)] = view = (IntPtr)v;
                }
                var stream = new D3D11_VIDEO_PROCESSOR_STREAM { Enable = true, pInputSurface = _pictureView };
                _videoContext->VideoProcessorBlt(_converter, (ID3D11VideoProcessorOutputView*)view, 0, 1, &stream);
            }
            finally { texture->Release(); }
        }

        /// <summary>Interleaved 16-bit stereo starting at <paramref name="position"/>, counted in sound samples from the beginning.</summary>
        public void WriteSound(ReadOnlySpan<short> data, long position)
        {
            if (data.Length == 0) return;
            uint bytes = (uint)data.Length * 2;
            IMFMediaBuffer* buffer; IMFSample* sample;
            PInvoke.MFCreateMemoryBuffer(bytes, &buffer).ThrowOnFailure();
            try
            {
                byte* p;
                buffer->Lock(&p);
                data.CopyTo(new Span<short>(p, data.Length));
                buffer->Unlock();
                buffer->SetCurrentLength(bytes);
                PInvoke.MFCreateSample(&sample).ThrowOnFailure();
                try
                {
                    sample->AddBuffer(buffer);
                    long at = position * Second / SoundRate;
                    sample->SetSampleTime(at);
                    sample->SetSampleDuration((position + data.Length / 2) * Second / SoundRate - at);
                    _writer->WriteSample(_soundStream, sample);
                }
                finally { sample->Release(); }
            }
            finally { buffer->Release(); }
        }

        /// <summary>The current picture as pixels, for the preview card.</summary>
        public byte[] ReadPicture()
        {
            D3D11_TEXTURE2D_DESC d;
            _picture->GetDesc(&d);
            d.Usage = D3D11_USAGE.D3D11_USAGE_STAGING; d.BindFlags = 0; d.CPUAccessFlags = D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ;
            ID3D11Texture2D* copy;
            _device->CreateTexture2D(&d, null, &copy);
            try
            {
                _context->CopyResource((ID3D11Resource*)copy, (ID3D11Resource*)_picture);
                D3D11_MAPPED_SUBRESOURCE map;
                _context->Map((ID3D11Resource*)copy, 0, D3D11_MAP.D3D11_MAP_READ, 0, &map);
                var px = new byte[Width * Height * 4];
                for (int y = 0; y < Height; y++) Marshal.Copy((IntPtr)((byte*)map.pData + y * (long)map.RowPitch), px, y * Width * 4, Width * 4);
                _context->Unmap((ID3D11Resource*)copy, 0);
                for (int i = 3; i < px.Length; i += 4) px[i] = 255;
                return px;
            }
            finally { copy->Release(); }
        }

        /// <summary>Close the file properly: until then it has no table of contents and won't play.</summary>
        public void Finish()
        {
            if (!_begun || _finished) return;
            _finished = true;
            _writer->Finalize();
        }

        static void Free<T>(ref T* o) where T : unmanaged
        {
            if (o != null) ((Windows.Win32.System.Com.IUnknown*)o)->Release();
            o = null;
        }

        public void Dispose()
        {
            Free(ref _writer);
            foreach (var v in _outputs.Values) ((Windows.Win32.System.Com.IUnknown*)v)->Release();
            _outputs.Clear();
            if (_samples != null) _samples->UninitializeSampleAllocator();
            Free(ref _samples);
            Free(ref _pictureView);
            Free(ref _picture);
            Free(ref _converter);
            Free(ref _formats);
            Free(ref _videoContext);
            Free(ref _videoDevice);
            Free(ref _manager);
            Free(ref _context);
            Free(ref _device);
        }
    }
}
