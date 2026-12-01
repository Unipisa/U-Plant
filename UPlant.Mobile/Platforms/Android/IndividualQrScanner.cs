using Android.App;
using Android.Views;
using Android.Widget;
using ZXing;
using Camera = Android.Hardware.Camera;

namespace UPlant.Mobile;

// Camera preview is supplied by Android; only luminance bytes are used by ZXing.
#pragma warning disable CS0618
internal static class IndividualQrScanner
{
    public static async Task<Guid?> ScanAsync(MobileSession session, Func<string, string> translate)
    {
        if (await Permissions.RequestAsync<Permissions.Camera>() != PermissionStatus.Granted)
        {
            throw new PermissionException(translate("IndividualCameraPermission"));
        }

        var activity = Platform.CurrentActivity ?? throw new InvalidOperationException();
        var match = new TaskCompletionSource<Guid?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var metrics = activity.Resources!.DisplayMetrics!;
        using var frame = new PreviewFrame(activity);
        using var message = new TextView(activity) { Text = translate("IndividualScanHint") };
        using var layout = new LinearLayout(activity) { Orientation = Orientation.Vertical };
        layout.AddView(message, ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        layout.AddView(frame, ViewGroup.LayoutParams.MatchParent,
            (int)Math.Min(420 * metrics.Density, metrics.HeightPixels * 0.55));
        using var builder = new AlertDialog.Builder(activity);
        builder.SetTitle(translate("IndividualScanQr"));
        builder.SetView(layout);
        builder.SetNegativeButton(translate("Cancel"), (_, _) => { });
        using var dialog = builder.Create()!;
        dialog.DismissEvent += (_, _) => match.TrySetResult(null);

        using var camera = new Preview(activity, session, match, message, translate("IndividualInvalidQr"),
            frame.SetCameraSize);
        frame.Preview.Holder!.AddCallback(camera);
        dialog.Show();
        try
        {
            return await match.Task;
        }
        finally
        {
            frame.Preview.Holder?.RemoveCallback(camera);
            camera.Close();
            dialog.Dismiss();
        }
    }

    private sealed class PreviewFrame : FrameLayout
    {
        private int _cameraWidth;
        private int _cameraHeight;

        public PreviewFrame(Activity activity) : base(activity)
        {
            SetBackgroundColor(Android.Graphics.Color.Black);
            Preview = new SurfaceView(activity);
            AddView(Preview, new LayoutParams(LayoutParams.MatchParent, LayoutParams.MatchParent, GravityFlags.Center));
        }

        public SurfaceView Preview { get; }

        public void SetCameraSize(int width, int height)
        {
            _cameraWidth = width;
            _cameraHeight = height;
            FitPreview();
        }

        protected override void OnSizeChanged(int width, int height, int oldWidth, int oldHeight)
        {
            base.OnSizeChanged(width, height, oldWidth, oldHeight);
            FitPreview();
        }

        private void FitPreview()
        {
            if (Width == 0 || Height == 0 || _cameraWidth == 0 || _cameraHeight == 0
                || Preview.LayoutParameters is not LayoutParams parameters)
            {
                return;
            }

            var scale = Math.Min((double)Width / _cameraWidth, (double)Height / _cameraHeight);
            var width = Math.Max(1, (int)Math.Round(_cameraWidth * scale));
            var height = Math.Max(1, (int)Math.Round(_cameraHeight * scale));
            if (parameters.Width != width || parameters.Height != height)
            {
                parameters.Width = width;
                parameters.Height = height;
                Preview.LayoutParameters = parameters;
            }
        }
    }

    private sealed class Preview(Activity activity, MobileSession session, TaskCompletionSource<Guid?> match,
        TextView message, string invalidMessage, Action<int, int> setDisplaySize)
        : Java.Lang.Object, ISurfaceHolderCallback, Camera.IPreviewCallback
    {
        private Camera? _camera;
        private int _width;
        private int _height;
        private int _sensorOrientation;
        private int _displayOrientation = -1;
        private int _decoding;
        private long _nextFrame;

        public void SurfaceCreated(ISurfaceHolder holder)
        {
            try
            {
                using var info = new Camera.CameraInfo();
                var index = 0;
                for (; index < Camera.NumberOfCameras; index++)
                {
                    Camera.GetCameraInfo(index, info);
                    if (info.Facing == Android.Hardware.CameraFacing.Back)
                    {
                        break;
                    }
                }
                if (index >= Camera.NumberOfCameras)
                {
                    throw new InvalidOperationException();
                }
                _camera = Camera.Open(index) ?? throw new InvalidOperationException();
                using var parameters = _camera.GetParameters() ?? throw new InvalidOperationException();
                var size = parameters.SupportedPreviewSizes?
                    .OrderBy(item => Math.Abs(item.Width - 1280) + Math.Abs(item.Height - 720)).FirstOrDefault();
                if (size != null)
                {
                    parameters.SetPreviewSize(size.Width, size.Height);
                }
                if (parameters.SupportedFocusModes?.Contains(Camera.Parameters.FocusModeContinuousPicture) == true)
                {
                    parameters.FocusMode = Camera.Parameters.FocusModeContinuousPicture;
                }
                parameters.PreviewFormat = Android.Graphics.ImageFormatType.Nv21;
                _camera.SetParameters(parameters);
                using var actual = _camera.GetParameters();
                _width = actual!.PreviewSize!.Width;
                _height = actual.PreviewSize.Height;
                _sensorOrientation = info.Orientation;
                _displayOrientation = -1;
                UpdateDisplayOrientation();
                _camera.SetPreviewDisplay(holder);
                _camera.SetPreviewCallback(this);
                _camera.StartPreview();
            }
            catch (Exception ex) when (ex is Java.Lang.Exception or InvalidOperationException)
            {
                match.TrySetException(new InvalidOperationException("The camera is unavailable.", ex));
            }
        }

        public void SurfaceChanged(ISurfaceHolder holder, Android.Graphics.Format format, int width, int height) =>
            UpdateDisplayOrientation();

        private void UpdateDisplayOrientation()
        {
            var rotation = activity.WindowManager?.DefaultDisplay?.Rotation switch
            {
                SurfaceOrientation.Rotation90 => 90,
                SurfaceOrientation.Rotation180 => 180,
                SurfaceOrientation.Rotation270 => 270,
                _ => 0
            };
            var orientation = (_sensorOrientation - rotation + 360) % 360;
            if (_camera is not { } camera || orientation == _displayOrientation)
            {
                return;
            }

            camera.SetDisplayOrientation(orientation);
            _displayOrientation = orientation;
            // The camera callback still uses the original, unrotated dimensions.
            if (orientation is 90 or 270)
            {
                setDisplaySize(_height, _width);
            }
            else
            {
                setDisplaySize(_width, _height);
            }
        }
        public void SurfaceDestroyed(ISurfaceHolder holder) => Close();

        public void OnPreviewFrame(byte[]? data, Camera? camera)
        {
            var now = Environment.TickCount64;
            if (data == null || match.Task.IsCompleted || now < _nextFrame || Interlocked.Exchange(ref _decoding, 1) != 0)
            {
                return;
            }
            _nextFrame = now + 250;
            _ = Task.Run(() =>
            {
                try
                {
                    var source = new PlanarYUVLuminanceSource(data, _width, _height, 0, 0, _width, _height, false);
                    var reader = new BarcodeReaderGeneric
                    {
                        AutoRotate = true,
                        Options = new ZXing.Common.DecodingOptions { PossibleFormats = [BarcodeFormat.QR_CODE] }
                    };
                    var text = reader.Decode(source)?.Text;
                    if (text != null && session.TryReadIndividualQr(text, out var id))
                    {
                        match.TrySetResult(id);
                    }
                    else if (text != null)
                    {
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            if (!match.Task.IsCompleted)
                            {
                                message.Text = invalidMessage;
                            }
                        });
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                }
                finally
                {
                    Volatile.Write(ref _decoding, 0);
                }
            });
        }

        public void Close()
        {
            if (_camera is not { } camera)
            {
                return;
            }
            _camera = null;
            try
            {
                camera.SetPreviewCallback(null);
                camera.StopPreview();
            }
            catch (Java.Lang.RuntimeException ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
            finally
            {
                camera.Release();
                camera.Dispose();
            }
        }
    }
}
#pragma warning restore CS0618
