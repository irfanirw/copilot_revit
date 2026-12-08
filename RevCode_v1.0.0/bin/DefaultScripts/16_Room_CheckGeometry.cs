using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;

public static class GeneratedCommand
{
    class Seg2D
    {
        public XYZ A;
        public XYZ B;
        public ElementId RoomId;

        public Seg2D(XYZ a, XYZ b, ElementId roomId)
        {
            A = a;
            B = b;
            RoomId = roomId;
        }
    }

    public static string Execute(UIApplication uiApp)
    {
        Document doc = uiApp.ActiveUIDocument.Document;

        double pointTol = UnitUtils.ConvertToInternalUnits(2.0, UnitTypeId.Millimeters);
        double minSegLen = UnitUtils.ConvertToInternalUnits(1.0, UnitTypeId.Millimeters);

        SpatialElementBoundaryOptions opt = new SpatialElementBoundaryOptions();
        opt.SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Finish;

        List<string> branchedRooms = new List<string>();
        List<string> notPlacedRooms = new List<string>();
        List<string> redundantRooms = new List<string>();

        var rooms = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .Cast<Room>()
            .ToList();

        string RoomLabel(Room r)
        {
            string levelName = "";
            try
            {
                Level lvl = doc.GetElement(r.LevelId) as Level;
                levelName = lvl != null ? lvl.Name : "";
            }
            catch { }

            return string.Format(
                "Room: {0} | Number: {1} | Level: {2} | Id: {3}",
                r.Name,
                r.Number,
                levelName,
                r.Id.IntegerValue);
        }

        string PointKey(XYZ p)
        {
            double x = Math.Round(p.X / pointTol) * pointTol;
            double y = Math.Round(p.Y / pointTol) * pointTol;
            double z = Math.Round(p.Z / pointTol) * pointTol;

            return string.Format("{0:F5}|{1:F5}|{2:F5}", x, y, z);
        }

        double Dist2D(XYZ a, XYZ b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        double Cross2D(XYZ a, XYZ b, XYZ c)
        {
            double abx = b.X - a.X;
            double aby = b.Y - a.Y;
            double acx = c.X - a.X;
            double acy = c.Y - a.Y;
            return abx * acy - aby * acx;
        }

        double Dot2D(XYZ a, XYZ b, XYZ c)
        {
            double abx = b.X - a.X;
            double aby = b.Y - a.Y;
            double acx = c.X - a.X;
            double acy = c.Y - a.Y;
            return abx * acx + aby * acy;
        }

        bool PointOnSegment2D(XYZ p, XYZ a, XYZ b, double tol)
        {
            double len = Dist2D(a, b);
            if (len < tol) return false;

            double cross = Math.Abs(Cross2D(a, b, p));
            if (cross > tol * len) return false;

            double dot = Dot2D(a, b, p);
            if (dot < -tol) return false;

            double lenSq = len * len;
            if (dot > lenSq + tol) return false;

            return true;
        }

        double ParamOnSegment2D(XYZ p, XYZ a, XYZ b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double lenSq = dx * dx + dy * dy;

            if (lenSq < 1e-12) return 0.0;

            return ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq;
        }

        XYZ PointAtParam(XYZ a, XYZ b, double t)
        {
            return new XYZ(
                a.X + (b.X - a.X) * t,
                a.Y + (b.Y - a.Y) * t,
                a.Z + (b.Z - a.Z) * t);
        }

        bool TryLineIntersection2D(
            XYZ p1,
            XYZ p2,
            XYZ q1,
            XYZ q2,
            double tol,
            out XYZ ip,
            out double t,
            out double u)
        {
            ip = XYZ.Zero;
            t = 0.0;
            u = 0.0;

            double rx = p2.X - p1.X;
            double ry = p2.Y - p1.Y;
            double sx = q2.X - q1.X;
            double sy = q2.Y - q1.Y;

            double denom = rx * sy - ry * sx;

            if (Math.Abs(denom) < 1e-12)
                return false;

            double qpx = q1.X - p1.X;
            double qpy = q1.Y - p1.Y;

            t = (qpx * sy - qpy * sx) / denom;
            u = (qpx * ry - qpy * rx) / denom;

            if (t > tol && t < 1.0 - tol && u > tol && u < 1.0 - tol)
            {
                ip = PointAtParam(p1, p2, t);
                return true;
            }

            return false;
        }

        List<Seg2D> CurveToSmallSegments(Curve c, ElementId roomId)
        {
            List<Seg2D> result = new List<Seg2D>();

            IList<XYZ> pts = null;

            try
            {
                pts = c.Tessellate();
            }
            catch
            {
                pts = new List<XYZ>() { c.GetEndPoint(0), c.GetEndPoint(1) };
            }

            if (pts == null || pts.Count < 2)
                return result;

            for (int i = 0; i < pts.Count - 1; i++)
            {
                XYZ a = pts[i];
                XYZ b = pts[i + 1];

                if (Dist2D(a, b) >= minSegLen)
                    result.Add(new Seg2D(a, b, roomId));
            }

            return result;
        }

        bool HasPolyCurveBranchedIssue(Room room, out string reason)
        {
            reason = "";

            List<Seg2D> rawSegs = new List<Seg2D>();

            IList<IList<BoundarySegment>> loops = null;

            try
            {
                loops = room.GetBoundarySegments(opt);
            }
            catch (Exception ex)
            {
                reason = "Boundary extraction failed: " + ex.Message;
                return true;
            }

            if (loops == null || loops.Count == 0)
            {
                reason = "No boundary loops returned";
                return false;
            }

            foreach (IList<BoundarySegment> loop in loops)
            {
                foreach (BoundarySegment bs in loop)
                {
                    Curve c = null;

                    try
                    {
                        c = bs.GetCurve();
                    }
                    catch
                    {
                        continue;
                    }

                    if (c == null)
                        continue;

                    rawSegs.AddRange(CurveToSmallSegments(c, room.Id));
                }
            }

            if (rawSegs.Count < 3)
            {
                reason = "Too few boundary segments";
                return false;
            }

            Dictionary<int, List<double>> splitParams = new Dictionary<int, List<double>>();

            for (int i = 0; i < rawSegs.Count; i++)
            {
                splitParams[i] = new List<double>() { 0.0, 1.0 };
            }

            int tJunctionCount = 0;
            int crossingCount = 0;
            int overlapLikeCount = 0;

            for (int i = 0; i < rawSegs.Count; i++)
            {
                Seg2D s1 = rawSegs[i];

                for (int j = i + 1; j < rawSegs.Count; j++)
                {
                    Seg2D s2 = rawSegs[j];

                    if (Dist2D(s1.A, s2.A) < pointTol ||
                        Dist2D(s1.A, s2.B) < pointTol ||
                        Dist2D(s1.B, s2.A) < pointTol ||
                        Dist2D(s1.B, s2.B) < pointTol)
                    {
                        continue;
                    }

                    // T-junction checks:
                    // endpoint of one segment lies on middle of another segment.
                    if (PointOnSegment2D(s1.A, s2.A, s2.B, pointTol))
                    {
                        double u = ParamOnSegment2D(s1.A, s2.A, s2.B);
                        if (u > 0.001 && u < 0.999)
                        {
                            splitParams[j].Add(u);
                            tJunctionCount++;
                        }
                    }

                    if (PointOnSegment2D(s1.B, s2.A, s2.B, pointTol))
                    {
                        double u = ParamOnSegment2D(s1.B, s2.A, s2.B);
                        if (u > 0.001 && u < 0.999)
                        {
                            splitParams[j].Add(u);
                            tJunctionCount++;
                        }
                    }

                    if (PointOnSegment2D(s2.A, s1.A, s1.B, pointTol))
                    {
                        double t = ParamOnSegment2D(s2.A, s1.A, s1.B);
                        if (t > 0.001 && t < 0.999)
                        {
                            splitParams[i].Add(t);
                            tJunctionCount++;
                        }
                    }

                    if (PointOnSegment2D(s2.B, s1.A, s1.B, pointTol))
                    {
                        double t = ParamOnSegment2D(s2.B, s1.A, s1.B);
                        if (t > 0.001 && t < 0.999)
                        {
                            splitParams[i].Add(t);
                            tJunctionCount++;
                        }
                    }

                    // True crossing checks.
                    XYZ ip;
                    double ti;
                    double uj;

                    if (TryLineIntersection2D(s1.A, s1.B, s2.A, s2.B, 0.001, out ip, out ti, out uj))
                    {
                        splitParams[i].Add(ti);
                        splitParams[j].Add(uj);
                        crossingCount++;
                    }

                    // Colinear overlap-like checks.
                    double c1 = Math.Abs(Cross2D(s1.A, s1.B, s2.A));
                    double c2 = Math.Abs(Cross2D(s1.A, s1.B, s2.B));
                    double len1 = Dist2D(s1.A, s1.B);

                    if (len1 > pointTol && c1 < pointTol * len1 && c2 < pointTol * len1)
                    {
                        bool anyEndpointOnOther =
                            PointOnSegment2D(s2.A, s1.A, s1.B, pointTol) ||
                            PointOnSegment2D(s2.B, s1.A, s1.B, pointTol) ||
                            PointOnSegment2D(s1.A, s2.A, s2.B, pointTol) ||
                            PointOnSegment2D(s1.B, s2.A, s2.B, pointTol);

                        if (anyEndpointOnOther)
                            overlapLikeCount++;
                    }
                }
            }

            Dictionary<string, int> degree = new Dictionary<string, int>();
            Dictionary<string, XYZ> nodePoint = new Dictionary<string, XYZ>();

            int graphEdgeCount = 0;

            for (int i = 0; i < rawSegs.Count; i++)
            {
                Seg2D s = rawSegs[i];

                List<double> pars = splitParams[i]
                    .Where(x => x >= 0.0 && x <= 1.0)
                    .Distinct()
                    .OrderBy(x => x)
                    .ToList();

                for (int k = 0; k < pars.Count - 1; k++)
                {
                    double t0 = pars[k];
                    double t1 = pars[k + 1];

                    if (Math.Abs(t1 - t0) < 1e-7)
                        continue;

                    XYZ a = PointAtParam(s.A, s.B, t0);
                    XYZ b = PointAtParam(s.A, s.B, t1);

                    if (Dist2D(a, b) < minSegLen)
                        continue;

                    string ka = PointKey(a);
                    string kb = PointKey(b);

                    if (ka == kb)
                        continue;

                    if (!degree.ContainsKey(ka))
                    {
                        degree[ka] = 0;
                        nodePoint[ka] = a;
                    }

                    if (!degree.ContainsKey(kb))
                    {
                        degree[kb] = 0;
                        nodePoint[kb] = b;
                    }

                    degree[ka]++;
                    degree[kb]++;
                    graphEdgeCount++;
                }
            }

            if (graphEdgeCount < 3)
            {
                reason = "Too few usable graph edges";
                return false;
            }

            int branchNodes = degree.Values.Count(v => v > 2);
            int openNodes = degree.Values.Count(v => v == 1);
            int highDegree = degree.Values.Count(v => v >= 4);

            if (branchNodes > 0 || tJunctionCount > 0 || crossingCount > 0)
            {
                reason =
                    "Branch nodes: " + branchNodes +
                    ", open nodes: " + openNodes +
                    ", T-junctions: " + tJunctionCount +
                    ", crossings: " + crossingCount +
                    ", overlap-like pairs: " + overlapLikeCount;

                return true;
            }

            // Extra conservative check:
            // a clean room boundary graph should normally have all nodes degree 2.
            // Degree 1 indicates broken polycurve. Degree >2 indicates branched polycurve.
            if (openNodes > 0 || highDegree > 0)
            {
                reason =
                    "Abnormal boundary graph. Open nodes: " + openNodes +
                    ", high-degree nodes: " + highDegree +
                    ", overlap-like pairs: " + overlapLikeCount;

                return true;
            }

            reason = "No branched topology detected";
            return false;
        }

        // ============================================================
        // 1. NOT PLACED
        // ============================================================
        foreach (Room r in rooms)
        {
            if (r.Location == null)
            {
                notPlacedRooms.Add(RoomLabel(r));
            }
        }

        // ============================================================
        // 2. REDUNDANT / DUPLICATE PLACED LOCATION
        //    This is stronger than duplicate Name + Number.
        //    It checks rooms placed at nearly same XY location on same Level.
        // ============================================================
        var placedRooms = rooms
            .Where(r => r.Location is LocationPoint)
            .ToList();

        for (int i = 0; i < placedRooms.Count; i++)
        {
            Room a = placedRooms[i];
            LocationPoint lpa = a.Location as LocationPoint;
            if (lpa == null) continue;

            XYZ pa = lpa.Point;

            for (int j = i + 1; j < placedRooms.Count; j++)
            {
                Room b = placedRooms[j];
                LocationPoint lpb = b.Location as LocationPoint;
                if (lpb == null) continue;

                if (a.LevelId != b.LevelId)
                    continue;

                XYZ pb = lpb.Point;

                if (Dist2D(pa, pb) <= pointTol)
                {
                    redundantRooms.Add(RoomLabel(a) + " | Same placed point as Room Id: " + b.Id.IntegerValue);
                    redundantRooms.Add(RoomLabel(b) + " | Same placed point as Room Id: " + a.Id.IntegerValue);
                }
            }
        }

        // Also flag duplicate Number + Name on same level as a warning.
        var duplicateNameNumberGroups = rooms
            .Where(r => r.Location != null)
            .GroupBy(r =>
                r.LevelId.IntegerValue.ToString() + "|" +
                (r.Number ?? "").Trim().ToUpperInvariant() + "|" +
                (r.Name ?? "").Trim().ToUpperInvariant())
            .Where(g => g.Count() > 1)
            .ToList();

        foreach (var g in duplicateNameNumberGroups)
        {
            foreach (Room r in g)
            {
                redundantRooms.Add(RoomLabel(r) + " | Duplicate Name + Number on same level");
            }
        }

        // ============================================================
        // 3. POLYCURVE_BRANCHED
        // ============================================================
        foreach (Room r in rooms)
        {
            if (r.Location == null)
                continue;

            string reason;
            bool isBranched = HasPolyCurveBranchedIssue(r, out reason);

            if (isBranched)
            {
                branchedRooms.Add(RoomLabel(r) + " | " + reason);
            }
        }

        branchedRooms = branchedRooms.Distinct().OrderBy(x => x).ToList();
        notPlacedRooms = notPlacedRooms.Distinct().OrderBy(x => x).ToList();
        redundantRooms = redundantRooms.Distinct().OrderBy(x => x).ToList();

        StringBuilder sb = new StringBuilder();

        sb.AppendLine("ROOM QA/QC REPORT");
        sb.AppendLine("==========================================");
        sb.AppendLine();

        sb.AppendLine("1. ROOM GEOMETRY POLYCURVE_BRANCHED ISSUE");
        sb.AppendLine("------------------------------------------");
        if (branchedRooms.Count == 0)
        {
            sb.AppendLine("None");
        }
        else
        {
            foreach (string s in branchedRooms)
                sb.AppendLine(s);
        }

        sb.AppendLine();
        sb.AppendLine("2. NOT PLACED ISSUE");
        sb.AppendLine("------------------------------------------");
        if (notPlacedRooms.Count == 0)
        {
            sb.AppendLine("None");
        }
        else
        {
            foreach (string s in notPlacedRooms)
                sb.AppendLine(s);
        }

        sb.AppendLine();
        sb.AppendLine("3. REDUNDANT ISSUE");
        sb.AppendLine("------------------------------------------");
        if (redundantRooms.Count == 0)
        {
            sb.AppendLine("None");
        }
        else
        {
            foreach (string s in redundantRooms)
                sb.AppendLine(s);
        }

        sb.AppendLine();
        sb.AppendLine("SUMMARY");
        sb.AppendLine("------------------------------------------");
        sb.AppendLine("POLYCURVE_BRANCHED : " + branchedRooms.Count);
        sb.AppendLine("NOT PLACED         : " + notPlacedRooms.Count);
        sb.AppendLine("REDUNDANT          : " + redundantRooms.Count);

        string output = sb.ToString();

        TaskDialog.Show("Room QA/QC Report", output);

        return output;
    }
}