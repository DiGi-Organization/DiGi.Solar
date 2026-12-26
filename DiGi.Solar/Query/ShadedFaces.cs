using DiGi.Geometry.Planar;
using DiGi.Geometry.Planar.Classes;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Utilities;
using NetTopologySuite.Operation.Overlay;
using NetTopologySuite.Operation.OverlayNG;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DiGi.Solar
{
    public static partial class Query
    {
        /// <summary>
        /// Builds the shaded part of a receiver from its shadow faces: the shadows are merged into one hole-preserving union and each union face is clipped to the receiver.
        /// <para>This is the post-processing both shading solvers share, so the CPU <see cref="Classes.ShadingSolver"/> and the ComputeSharp solver cannot drift apart after the shadows are computed.</para>
        /// <para>Both steps run on a grid of <c>Core.Constants.Tolerance.Distance</c> (snap-rounding, vertices move by at most the grid size). In floating point NetTopologySuite can report success and leave a part of the shadow out, because the shadows of one body touch along edges that differ by a few last digits: a fully shaded wall then read as partly or wholly sunlit, and the rounding of the sine of the sun decided it, so two computers disagreed (DiGi-Organization/DiGi.Node#15).</para>
        /// <para>If the grid fails, the unmerged shadows are clipped to the receiver and capped at its area instead (<see cref="ShadowFaces(PolygonalFace2D?, IEnumerable{PolygonalFace2D})"/>): a failed merge reads as shade, overstated at worst, and never as full sun (DiGi-Organization/DiGi.Solar#8, #16).</para>
        /// <para>Part of the solar solver version of DiGi.GIS.Analytical.Solar: another merge gives other stored results.</para>
        /// </summary>
        /// <param name="polygonalFace2D_Receiver">The receiver face, in its own plane coordinates, or null when the receiver has no face to clip against.</param>
        /// <param name="polygonalFace2Ds_Shadow">The shadow faces, in the receiver's plane coordinates, as the solver produced them before merging; null or empty for a fully sunlit receiver.</param>
        /// <returns>The shaded faces of the receiver, empty when no shadow reaches it; or null when <paramref name="polygonalFace2D_Receiver"/> is null.</returns>
        public static List<PolygonalFace2D>? ShadedFaces(this PolygonalFace2D? polygonalFace2D_Receiver, IEnumerable<PolygonalFace2D>? polygonalFace2Ds_Shadow)
        {
            if (polygonalFace2D_Receiver == null)
            {
                return null;
            }

            List<PolygonalFace2D> polygonalFace2Ds_Result = [];

            List<PolygonalFace2D>? polygonalFace2Ds_Shadow_List = polygonalFace2Ds_Shadow?.ToList();
            if (polygonalFace2Ds_Shadow_List == null || polygonalFace2Ds_Shadow_List.Count == 0)
            {
                return polygonalFace2Ds_Result;
            }

            Polygon? polygon_Receiver = polygonalFace2D_Receiver.ToNTS();
            if (polygon_Receiver == null)
            {
                return ShadowFaces(polygonalFace2D_Receiver, polygonalFace2Ds_Shadow_List) ?? polygonalFace2Ds_Result;
            }

            List<NetTopologySuite.Geometries.Geometry> geometries_Shadow = [];
            foreach (PolygonalFace2D polygonalFace2D_Shadow in polygonalFace2Ds_Shadow_List)
            {
                if (polygonalFace2D_Shadow?.ToNTS() is Polygon polygon_Shadow)
                {
                    geometries_Shadow.Add(polygon_Shadow.IsValid ? polygon_Shadow : GeometryFixer.Fix(polygon_Shadow));
                }
            }

            if (geometries_Shadow.Count == 0)
            {
                return polygonalFace2Ds_Result;
            }

            NetTopologySuite.Geometries.Geometry geometry;
            try
            {
                PrecisionModel precisionModel = new(1.0 / Core.Constants.Tolerance.Distance);

                NetTopologySuite.Geometries.Geometry geometry_Receiver = polygon_Receiver.IsValid ? polygon_Receiver : GeometryFixer.Fix(polygon_Receiver);
                geometry = OverlayNG.Overlay(UnaryUnionNG.Union(geometries_Shadow, precisionModel), geometry_Receiver, SpatialFunction.Intersection, precisionModel);
            }
            catch (Exception exception) when (exception is TopologyException or NetTopologySuite.Utilities.AssertionFailedException or AggregateException)
            {
                return ShadowFaces(polygonalFace2D_Receiver, polygonalFace2Ds_Shadow_List) ?? polygonalFace2Ds_Result;
            }

            // The clip can also hold the lines and points where a shadow only touches the receiver; they have no area.
            foreach (NetTopologySuite.Geometries.Geometry geometry_Polygon in PolygonExtracter.GetPolygons(geometry))
            {
                if ((geometry_Polygon as Polygon)?.ToDiGi() is PolygonalFace2D polygonalFace2D)
                {
                    polygonalFace2Ds_Result.Add(polygonalFace2D);
                }
            }

            return polygonalFace2Ds_Result;
        }
    }
}
