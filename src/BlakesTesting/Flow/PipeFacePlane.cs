#nullable enable
using System;

namespace BlakesTesting.Flow
{
    /// <summary>
    ///     Where a 3D view's arrow is drawn: a flat plane that runs ALONG the pipe and lies just in front of it, as the
    ///     camera sees it. (A plane squarely facing the camera is not parallel to the pipe, so one end of the arrow sinks
    ///     into the pipe and is hidden.) A point laid out on the screen is moved along the line of sight onto the plane, so
    ///     the arrow and its text look the same on the sheet as if the plane faced the camera. No Revit types, so it is
    ///     tested without Revit.
    /// </summary>
    public sealed class PipeFacePlane
    {
        /// <summary>How far in front of the pipe's surface the plane is, feet (1/2"), so a coupling or hub does not cover the arrow.</summary>
        public const double Clearance = 0.5 / 12;

        /// <summary>Sine of the least angle between a plane and the line of sight (about 10 degrees) that it can be drawn on.</summary>
        public const double LeastFacing = 0.17;

        /// <summary>A snapped line's end further than this from the plane (feet) would be refused by Revit.</summary>
        public const double OnPlaneTolerance = 0.0005;

        private PipeFacePlane((double X, double Y, double Z) origin, (double X, double Y, double Z) x, (double X, double Y, double Z) y, (double X, double Y, double Z) normal)
        {
            Origin = origin;
            XAxis = x;
            YAxis = y;
            Normal = normal;
        }

        public (double X, double Y, double Z) Origin { get; }

        /// <summary>Along the pipe, the way upright text reads.</summary>
        public (double X, double Y, double Z) XAxis { get; }

        /// <summary>Across the pipe on the screen, up from the text.</summary>
        public (double X, double Y, double Z) YAxis { get; }

        /// <summary>Square to the pipe, toward the camera.</summary>
        public (double X, double Y, double Z) Normal { get; }

        /// <summary>The plane in front of the pipe from a to b, or null when the pipe points nearly at the camera.</summary>
        public static PipeFacePlane? Create((double X, double Y, double Z) a, (double X, double Y, double Z) b, double halfWidth,
            (double X, double Y, double Z) viewRight, (double X, double Y, double Z) viewUp)
        {
            (double X, double Y, double Z) toCamera = Cross(viewRight, viewUp);
            (double X, double Y, double Z) d = Add(b, a, -1);
            double length = Math.Sqrt(Dot(d, d));
            if (length < 1e-9) return null;
            d = Scale(d, 1 / length);

            (double X, double Y, double Z) n = Add(toCamera, d, -Dot(toCamera, d));
            double facing = Math.Sqrt(Dot(n, n));
            if (facing < LeastFacing) return null;
            n = Scale(n, 1 / facing);

            double across = Dot(d, viewRight);
            if (across < -1e-9 || (across <= 1e-9 && Dot(d, viewUp) < 0)) d = Scale(d, -1);
            return new PipeFacePlane(Add(a, n, halfWidth + Clearance), d, Cross(n, d), n);
        }

        /// <summary>The point where the line of sight through <paramref name="p"/> meets a plane.</summary>
        public static (double X, double Y, double Z) AlongSight((double X, double Y, double Z) p, (double X, double Y, double Z) sight,
            (double X, double Y, double Z) origin, (double X, double Y, double Z) normal) =>
            Add(p, sight, Dot(Add(origin, p, -1), normal) / Dot(sight, normal));

        /// <summary>
        ///     <see cref="AxisSnap.SnapEnd"/>, unless that would take the line off its plane: a pipe at 1/4" a foot is within
        ///     the snap's 2 degrees of level, but its arrow has to keep the pipe's slope.
        /// </summary>
        public static (double X, double Y, double Z) SnapOnPlane((double X, double Y, double Z) from, (double X, double Y, double Z) to, (double X, double Y, double Z) normal)
        {
            (double X, double Y, double Z) snapped = AxisSnap.SnapEnd(from, to);
            return Math.Abs(Dot(Add(snapped, to, -1), normal)) <= OnPlaneTolerance ? snapped : to;
        }

        public static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        private static (double X, double Y, double Z) Scale((double X, double Y, double Z) a, double k) => (a.X * k, a.Y * k, a.Z * k);

        /// <summary>a + b * k.</summary>
        private static (double X, double Y, double Z) Add((double X, double Y, double Z) a, (double X, double Y, double Z) b, double k) =>
            (a.X + b.X * k, a.Y + b.Y * k, a.Z + b.Z * k);

        private static (double X, double Y, double Z) Cross((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
            (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    }
}
