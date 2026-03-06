using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace StageManager
{
    public class CurvedWindowCard : System.Windows.Controls.UserControl
    {
        public static readonly DependencyProperty ThumbnailProperty =
            DependencyProperty.Register("Thumbnail", typeof(BitmapSource), typeof(CurvedWindowCard),
                new PropertyMetadata(null, OnChanged));

        public static readonly DependencyProperty TiltAngleProperty =
            DependencyProperty.Register("TiltAngle", typeof(double), typeof(CurvedWindowCard),
                new PropertyMetadata(-22.0, OnChanged));

        public BitmapSource Thumbnail
        {
            get => (BitmapSource)GetValue(ThumbnailProperty);
            set => SetValue(ThumbnailProperty, value);
        }
        public double TiltAngle
        {
            get => (double)GetValue(TiltAngleProperty);
            set => SetValue(TiltAngleProperty, value);
        }

        private Viewport3D _viewport;
        private GeometryModel3D _model;

        public CurvedWindowCard()
        {
            _viewport = new Viewport3D();
            _model = new GeometryModel3D();
            BuildScene();
            Content = _viewport;
        }

        private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is CurvedWindowCard c) c.Rebuild();
        }

        private void BuildScene()
        {
            _viewport.Camera = new PerspectiveCamera
            {
                Position = new Point3D(0, 0, 3.2),
                LookDirection = new Vector3D(0, 0, -1),
                UpDirection = new Vector3D(0, 1, 0),
                FieldOfView = 40
            };

            var modelGroup = new Model3DGroup();
            modelGroup.Children.Add(new AmbientLight(Colors.White));
            modelGroup.Children.Add(_model);
            _viewport.Children.Add(new ModelVisual3D { Content = modelGroup });

            Rebuild();
        }

        private void Rebuild()
        {
            if (Thumbnail == null) return;

            // Flat mesh - just a simple quad subdivided slightly for clean rendering
            int cols = 2;
            int rows = 2;
            var mesh = new MeshGeometry3D();
            var positions = new Point3DCollection();
            var texCoords = new System.Windows.Media.PointCollection();
            var indices = new Int32Collection();

            double aspect = 115.0 / 170.0;
            double tiltRad = TiltAngle * Math.PI / 180.0;

            for (int r = 0; r <= rows; r++)
            {
                for (int c = 0; c <= cols; c++)
                {
                    double u = (double)c / cols;
                    double v = (double)r / rows;

                    double x = (u - 0.5) * 2.0;
                    double y = (0.5 - v) * 2.0 * aspect;
                    double z = 0;

                    // Apply Y-axis rotation (tilt)
                    double newX = x * Math.Cos(tiltRad) - z * Math.Sin(tiltRad);
                    double newZ = x * Math.Sin(tiltRad) + z * Math.Cos(tiltRad);

                    positions.Add(new Point3D(newX, y, newZ));
                    texCoords.Add(new System.Windows.Point(u, v));
                }
            }

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int i0 = r * (cols + 1) + c;
                    int i1 = i0 + 1;
                    int i2 = i0 + (cols + 1);
                    int i3 = i2 + 1;
                    indices.Add(i0); indices.Add(i2); indices.Add(i1);
                    indices.Add(i1); indices.Add(i2); indices.Add(i3);
                }
            }

            mesh.Positions = positions;
            mesh.TextureCoordinates = texCoords;
            mesh.TriangleIndices = indices;

            _model.Geometry = mesh;
            _model.Material = new DiffuseMaterial(new ImageBrush(Thumbnail) { Stretch = Stretch.Fill });
        }
    }
}
