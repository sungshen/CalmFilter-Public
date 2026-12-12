using OpenCvSharp;

namespace ControlCenter;

internal sealed class FovDemoForm : Form
{
    internal const string LaunchArgument = "--fov-demo";
    internal const string WindowTitle = "FOV Demo - 105°";
    internal const string ClipName = "FovDemo105.mp4";

    internal static void Run()
    {
        using var video = new VideoCapture(Path.Combine(AppContext.BaseDirectory, ClipName), VideoCaptureAPIs.FFMPEG);
        if (!video.IsOpened())
        {
            MessageBox.Show("FOV 데모 영상을 열 수 없습니다.", WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        using var frame = new Mat();
        using var timer = new System.Windows.Forms.Timer { Interval = 33 };
        using var form = new FovDemoForm(video, frame, timer);
        Application.Run(form);
    }

    private FovDemoForm(VideoCapture video, Mat frame, System.Windows.Forms.Timer timer)
    {
        Text = WindowTitle;
        ClientSize = new System.Drawing.Size(640, 360);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        var picture = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.Black
        };
        Controls.Add(picture);

        timer.Tick += (_, _) =>
        {
            if (!video.Read(frame) || frame.Empty())
            {
                video.PosFrames = 0;
                return;
            }

            Cv2.ImEncode(".bmp", frame, out byte[] pixels);
            using var stream = new MemoryStream(pixels);
            using var bitmap = new Bitmap(stream);
            var previous = picture.Image;
            picture.Image = new Bitmap(bitmap);
            previous?.Dispose();
        };
        Shown += (_, _) => timer.Start();
        FormClosed += (_, _) =>
        {
            timer.Stop();
            picture.Image?.Dispose();
        };
    }
}
