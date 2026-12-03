using FinalProject.Anchoring;
using NUnit.Framework;
using UnityEngine;

namespace FinalProject.Tests
{
    public class PassthroughImageMathTests
    {
        [Test]
        public void Intrinsics_SameAspect_ScaleUniformly()
        {
            PassthroughImageMath.ImageIntrinsics(new Vector2(800, 800), new Vector2(640, 480),
                new Vector2Int(1280, 960), new Vector2Int(640, 480), out var fx, out var fy, out var cx, out var cy);
            Assert.That(fx, Is.EqualTo(400).Within(1e-9));
            Assert.That(fy, Is.EqualTo(400).Within(1e-9));
            Assert.That(cx, Is.EqualTo(320).Within(1e-9));
            Assert.That(cy, Is.EqualTo(240).Within(1e-9));
        }

        [Test]
        public void Intrinsics_SquareSensorToFourThree_CropsTopAndBottom()
        {
            // 1280x1280 sensor delivered as 1280x960: the middle 960 rows, no scaling.
            PassthroughImageMath.ImageIntrinsics(new Vector2(900, 900), new Vector2(650, 630),
                new Vector2Int(1280, 1280), new Vector2Int(1280, 960), out var fx, out _, out var cx, out var cy);
            Assert.That(fx, Is.EqualTo(900).Within(1e-9));
            Assert.That(cx, Is.EqualTo(650).Within(1e-9));
            Assert.That(cy, Is.EqualTo(630 - 160).Within(1e-9));
        }

        [Test]
        public void Intrinsics_MatchMetaViewportMapping()
        {
            // A sensor point must land on the same image pixel as PassthroughCameraAccess.WorldToViewportPoint
            // would put it: crop the centered region with the image's aspect, then scale.
            var sensor = new Vector2Int(1280, 1280);
            var image = new Vector2Int(1280, 960);
            var focal = new Vector2(870, 870);
            var principal = new Vector2(642, 636); // measured from the sensor's top edge
            PassthroughImageMath.ImageIntrinsics(focal, principal, sensor, image, out var fx, out var fy, out var cx, out var cy);

            var direction = new Vector3(0.1f, -0.2f, 1f); // OpenCV camera frame (y down)
            var u = fx * direction.x / direction.z + cx;
            var v = fy * direction.y / direction.z + cy;

            // Meta's mapping, in its bottom-up viewport convention.
            var viewportPrincipal = new Vector2(principal.x, sensor.y - principal.y);
            var sensorX = direction.x * focal.x + viewportPrincipal.x;
            var sensorY = -direction.y * focal.y + viewportPrincipal.y;
            var cropY = (sensor.y - 960f) * 0.5f;
            var viewportX = sensorX / sensor.x;
            var viewportY = (sensorY - cropY) / 960f;

            Assert.That(u / image.x, Is.EqualTo(viewportX).Within(1e-5));
            Assert.That(1.0 - v / image.y, Is.EqualTo(viewportY).Within(1e-5));
        }

        [Test]
        public void Luma_FlipsRowsAndWeightsChannels()
        {
            // 2x2 image, bottom row first: bottom = white, top = black.
            var source = new[]
            {
                new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255),
                new Color32(0, 0, 0, 255), new Color32(0, 0, 0, 255),
            };
            var destination = new byte[3 * 2]; // stride 3
            PassthroughImageMath.RgbaToLuma(source, 2, 2, true, destination, 3);
            Assert.That(destination[0], Is.EqualTo(0));   // top row first
            Assert.That(destination[1], Is.EqualTo(0));
            Assert.That(destination[3], Is.GreaterThanOrEqualTo(254));
            Assert.That(destination[4], Is.GreaterThanOrEqualTo(254));

            PassthroughImageMath.RgbaToLuma(source, 2, 2, false, destination, 3);
            Assert.That(destination[0], Is.GreaterThanOrEqualTo(254));
        }
    }
}
