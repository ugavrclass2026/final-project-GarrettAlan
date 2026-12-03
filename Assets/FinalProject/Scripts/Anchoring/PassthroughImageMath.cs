using System;
using UnityEngine;

namespace FinalProject.Anchoring
{
    /// <summary>
    /// Pure math for turning Meta Passthrough Camera Access images into what the AprilTag detector needs.
    /// Kept separate from <see cref="PassthroughAprilTagDetector"/> so it can be unit tested.
    /// </summary>
    public static class PassthroughImageMath
    {
        /// <summary>
        /// Pinhole intrinsics for the delivered camera image, in the OpenCV convention the AprilTag
        /// library uses (origin at the image's top-left, y down, pixels of the delivered image).
        ///
        /// Passthrough Camera Access reports the intrinsics at the sensor's full resolution. The image it
        /// delivers is the largest centered region of the sensor with the image's aspect ratio, scaled to
        /// the image size (the same crop as its own CalcSensorCropRegion). The principal point is
        /// measured from the sensor's top edge, which matches OpenCV.
        /// </summary>
        public static void ImageIntrinsics(Vector2 focalLength, Vector2 principalPoint, Vector2Int sensorResolution,
            Vector2Int imageResolution, out double fx, out double fy, out double cx, out double cy)
        {
            if (sensorResolution.x <= 0 || sensorResolution.y <= 0)
                throw new ArgumentException("Sensor resolution must be positive.", nameof(sensorResolution));

            var scaleX = (double)imageResolution.x / sensorResolution.x;
            var scaleY = (double)imageResolution.y / sensorResolution.y;
            var scale = Math.Max(scaleX, scaleY); // sensor pixels -> image pixels
            var cropX = (sensorResolution.x - imageResolution.x / scale) * 0.5;
            var cropY = (sensorResolution.y - imageResolution.y / scale) * 0.5;

            fx = focalLength.x * scale;
            fy = focalLength.y * scale;
            cx = (principalPoint.x - cropX) * scale;
            cy = (principalPoint.y - cropY) * scale;
        }

        /// <summary>
        /// Writes the luma of an RGBA image into an 8-bit grayscale buffer. Rows are flipped when
        /// <paramref name="flipVertically"/> is set: Passthrough Camera Access textures store the bottom
        /// row first (Unity's texture convention), the AprilTag library wants the top row first.
        /// </summary>
        public static void RgbaToLuma(ReadOnlySpan<Color32> source, int width, int height, bool flipVertically,
            Span<byte> destination, int destinationStride)
        {
            if (source.Length < width * height)
                throw new ArgumentException("Source is smaller than width * height.", nameof(source));
            if (destinationStride < width || destination.Length < destinationStride * (height - 1) + width)
                throw new ArgumentException("Destination is too small.", nameof(destination));

            for (var y = 0; y < height; y++)
            {
                var sourceRow = source.Slice((flipVertically ? height - 1 - y : y) * width, width);
                var destinationRow = destination.Slice(y * destinationStride, width);
                for (var x = 0; x < width; x++)
                {
                    var c = sourceRow[x];
                    destinationRow[x] = (byte)((77 * c.r + 150 * c.g + 29 * c.b) >> 8); // BT.601 luma
                }
            }
        }
    }
}
