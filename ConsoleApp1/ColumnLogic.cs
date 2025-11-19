using Newtonsoft.Json; // JSON 파싱
using System;
using System.Collections.Generic;
using System.IO;
using Tekla.Structures.Geometry3d; // Tekla API
using Tekla.Structures.Model; // Tekla API
using System.Windows.Forms;
using System.Linq; // OrderByDescending, Max를 위해 필수!

namespace ConsoleApp1
{
    public class ColumnLogic
    {
        // 1. 메인 함수: 기둥 생성 루프
        public void CreateColumns(Model myModel, string jsonFilePath)
        {
            string jsonContent = File.ReadAllText(jsonFilePath);
            RootColumnData columnData = JsonConvert.DeserializeObject<RootColumnData>(jsonContent);

            var elevationMap = new Dictionary<int, (double BottomZ, double TopZ)>()
            {
                { 1, (0, 4000) }, { 2, (4000, 8000) }, { 3, (8000, 11000) },
                { 4, (11000, 14000) }, { 5, (14000, 17000) }
            };

            double baseX = 1000;
            double baseY = 1000;

            var sortedLayers = columnData.Layerset.OrderByDescending(l => l.Layer).ToList();

            double slabThickness = 100.0;
            double rebarDiameter = 25.0;
            double spliceLength = (50 * rebarDiameter) + slabThickness;

            for (int i = 0; i < sortedLayers.Count; i++)
            {
                var currentLayer = sortedLayers[i];

                if (!elevationMap.ContainsKey(currentLayer.Layer)) continue;
                (double bottomZ, double topZ) = elevationMap[currentLayer.Layer];

                double topOffset;
                double bottomOffset;

                // 1. 상단(Top) 높이 결정
                if (i == 0) // 맨 윗층
                {
                    topOffset = -100.0;
                }
                else
                {
                    topOffset = 0.0;
                }

                // 2. 하단(Bottom) 높이 결정
                if (i == sortedLayers.Count - 1) // 맨 아랫층
                {
                    bottomOffset = 0.0;
                }
                else
                {
                    var nextLayer = sortedLayers[i + 1]; // 바로 아래층

                    if (DoShapesMatch(currentLayer, nextLayer))
                    {
                        bottomOffset = 0.0; // 모양 같음
                    }
                    else
                    {
                        bottomOffset = -spliceLength; // 모양 다름
                    }
                }

                string profileString = "";
                if (currentLayer.ColumnType == "Circle")
                    profileString = $"D{currentLayer.TypeCircleDetail.Diameter}";
                else if (currentLayer.ColumnType == "Square")
                    profileString = $"{currentLayer.TypeSquareDetail.W1}*{currentLayer.TypeSquareDetail.W2}";

                if (string.IsNullOrEmpty(profileString)) continue;

                Beam teklaColumn = new Beam();
                teklaColumn.Name = $"{columnData.Sign}_L{currentLayer.Layer}";
                teklaColumn.Profile.ProfileString = profileString;
                teklaColumn.Material.MaterialString = "C20";
                teklaColumn.Position.Plane = Position.PlaneEnum.MIDDLE;
                teklaColumn.Position.Depth = Position.DepthEnum.MIDDLE;
                teklaColumn.StartPoint = new Point(baseX, baseY, bottomZ);
                teklaColumn.EndPoint = new Point(baseX, baseY, topZ);

                bool isInserted = teklaColumn.Insert();

                if (isInserted)
                {
                    CreateRebarForLayer(teklaColumn, currentLayer, topOffset, bottomOffset);
                }
            }
            myModel.CommitChanges("Imported columns via EXE");
        }

        // 층간 모양 비교 헬퍼 함수
        private bool DoShapesMatch(LayerSetItem layerA, LayerSetItem layerB)
        {
            if (layerA == null || layerB == null) return false;
            if (layerA.ColumnType != layerB.ColumnType) return false;

            try
            {
                if (layerA.ColumnType == "Circle")
                {
                    return layerA.TypeCircleDetail.Diameter == layerB.TypeCircleDetail.Diameter;
                }
                else if (layerA.ColumnType == "Square")
                {
                    return (layerA.TypeSquareDetail.W1 == layerB.TypeSquareDetail.W1) &&
                           (layerA.TypeSquareDetail.W2 == layerB.TypeSquareDetail.W2);
                }
            }
            catch { return false; }

            return true;
        }

        // 2. 라우터(분배기) 함수
        private void CreateRebarForLayer(Beam fatherColumn, LayerSetItem layerData, double topOffset, double bottomOffset)
        {
            string type = layerData.ColumnType;
            string cleanType = type.Trim();

            if (cleanType.Equals("Circle", StringComparison.OrdinalIgnoreCase))
            {
                if (layerData.TypeCircleDetail == null || layerData.TypeCircleDetail.MainBarSet == null) return;

                CreateCircleRebars(fatherColumn, layerData, layerData.TypeCircleDetail, topOffset, bottomOffset);
                CreateCircleStirrups(fatherColumn, layerData, layerData.TypeCircleDetail);
            }
            else if (cleanType.Equals("Square", StringComparison.OrdinalIgnoreCase))
            {
                if (layerData.TypeSquareDetail == null || layerData.TypeSquareDetail.MainBarSet == null) return;

                // ★ [수정됨] 맵의 변수명 변경 (barDataMap)
                var barDataMap = CreateSquareMainBars(fatherColumn, layerData, layerData.TypeSquareDetail, topOffset, bottomOffset);

                if (barDataMap != null && barDataMap.Count > 0)
                {
                    // "걸림점" 시각화 함수 호출
                    //VisualizeCatchPoints(fatherColumn, barDataMap);

                    // 띠철근 생성은 일단 주석 처리 (사용자 요청)
                    CreateSquareStirrups(fatherColumn, layerData, layerData.TypeSquareDetail, barDataMap);
                }
            }
        }

        // 3. 원형 주근
        private void CreateCircleRebars(Beam fatherColumn, LayerSetItem layer, TypeCircleDetail detail, double topOffset, double bottomOffset)
        {
            try
            {
                Dictionary<string, int> typeToSizeMap = new Dictionary<string, int>();
                if (detail.MainBarTypeList != null)
                {
                    foreach (var dict in detail.MainBarTypeList)
                    {
                        foreach (var kvp in dict)
                        {
                            if (!typeToSizeMap.ContainsKey(kvp.Key))
                                typeToSizeMap.Add(kvp.Key, kvp.Value.MainBarT);
                        }
                    }
                }

                double colRadius = detail.Diameter / 2.0;
                double cover = layer.ConcreteCover;
                double stirrupDia = detail.MainLinkT;
                double mainBarRadius = 25.0 / 2.0;
                double placeRadius = colRadius - cover - stirrupDia - mainBarRadius;
                double startOffsetAngle = 180.0;
                bool isClockwise = false;
                Point centerPoint = fatherColumn.StartPoint;

                double rebarTopZ = fatherColumn.EndPoint.Z + topOffset;
                double rebarBottomZ = fatherColumn.StartPoint.Z + bottomOffset;

                int totalCount = detail.MainBarSetN;
                double angleStep = 360.0 / totalCount;

                foreach (var barItem in detail.MainBarSet)
                {
                    int barSize = 25;
                    if (typeToSizeMap.ContainsKey(barItem.TypeId))
                        barSize = typeToSizeMap[barItem.TypeId];

                    double step = (barItem.MainBarNum - 1) * angleStep;
                    if (isClockwise) step = -step;
                    double currentAngleDeg = startOffsetAngle + step;
                    double currentAngleRad = currentAngleDeg * (Math.PI / 180.0);

                    double x = centerPoint.X + (placeRadius * Math.Cos(currentAngleRad));
                    double y = centerPoint.Y + (placeRadius * Math.Sin(currentAngleRad));

                    RebarGroup singleBar = new RebarGroup();
                    singleBar.Name = $"MainBar_{barItem.TypeId}_{barItem.MainBarNum}";
                    singleBar.Father = fatherColumn;
                    singleBar.Size = barSize.ToString();
                    singleBar.Grade = "SD400";
                    singleBar.RadiusValues.Add(0.0);
                    singleBar.OnPlaneOffsets.Add(0.0);
                    singleBar.Class = 2;

                    Polygon poly = new Polygon();
                    poly.Points.Add(new Point(x, y, rebarBottomZ));
                    poly.Points.Add(new Point(x, y, rebarTopZ));
                    singleBar.Polygons.Add(poly);

                    singleBar.StartPoint = new Point(x, y, rebarBottomZ);
                    singleBar.EndPoint = new Point(x + 100, y, rebarBottomZ);
                    singleBar.SpacingType = BaseRebarGroup.RebarGroupSpacingTypeEnum.SPACING_TYPE_EXACT_NUMBER;
                    singleBar.Spacings.Add(1.0);

                    singleBar.Insert();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"❌ 상세 배근 에러: {ex.Message}");
            }
        }

        // 4. 원형 대근
        private void CreateCircleStirrups(Beam fatherColumn, LayerSetItem layer, TypeCircleDetail detail)
        {
            try
            {
                double stirrupDia = detail.MainLinkT;
                double spacing = detail.MainLinkS;
                double cover = layer.ConcreteCover;
                double colRadius = detail.Diameter / 2.0;
                double radius = colRadius - cover - (stirrupDia / 2.0);

                RebarGroup stirrup = new RebarGroup();
                stirrup.Name = "Stirrup_Circle";
                stirrup.Father = fatherColumn;
                stirrup.Size = "10";
                stirrup.Grade = "SD400";
                stirrup.Class = 4;
                Point center = fatherColumn.StartPoint;
                double bottomZ = fatherColumn.StartPoint.Z;
                Polygon poly = new Polygon();
                int segments = 36;

                for (int i = 0; i <= segments + 1; i++)
                {
                    double angle = i * (360.0 / segments) + 190;
                    double radian = angle * (Math.PI / 180.0);
                    double x = center.X + (radius * Math.Cos(radian));
                    double y = center.Y + (radius * Math.Sin(radian));
                    poly.Points.Add(new Point(x, y, bottomZ));
                    stirrup.RadiusValues.Add(0.0);
                }

                stirrup.Polygons.Add(poly);
                stirrup.StartPoint = new Point(center.X, center.Y, bottomZ);
                stirrup.EndPoint = new Point(center.X, center.Y, fatherColumn.EndPoint.Z);
                stirrup.SpacingType = BaseRebarGroup.RebarGroupSpacingTypeEnum.SPACING_TYPE_TARGET_SPACE;
                stirrup.Spacings.Add(spacing);
                stirrup.StartHook.Shape = RebarHookData.RebarHookShapeEnum.HOOK_90_DEGREES;
                stirrup.EndHook.Shape = RebarHookData.RebarHookShapeEnum.HOOK_90_DEGREES;

                if (!stirrup.Insert())
                {
                    MessageBox.Show("❌ 대근 생성 실패 (규격/강종 문제일 수 있음)");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"❌ 대근 에러: {ex.Message}");
            }
        }

        // 5. 사각형 주근
        // ★ [수정] 반환 타입 변경: Dictionary<int, (Point, int)>
        private Dictionary<int, (Point, int)> CreateSquareMainBars(Beam fatherColumn, LayerSetItem layer, TypeSquareDetail detail, double topOffset, double bottomOffset)
        {
            // ★ [수정] 맵 변수 타입 변경
            var barDataMap = new Dictionary<int, (Point, int)>();
            try
            {
                Dictionary<string, int> typeToSizeMap = new Dictionary<string, int>();
                if (detail.MainBarTypeList != null)
                {
                    foreach (var dict in detail.MainBarTypeList)
                    {
                        foreach (var kvp in dict)
                        {
                            if (!typeToSizeMap.ContainsKey(kvp.Key))
                                typeToSizeMap.Add(kvp.Key, kvp.Value.MainBarT);
                        }
                    }
                }

                double width = detail.W1;
                double depth = detail.W2;
                double cover = layer.ConcreteCover;
                Point center = fatherColumn.StartPoint;

                double stirrupDia = 10.0;
                if (detail.Link != null && detail.Link.Count > 0 && detail.Link[0] != null)
                    stirrupDia = detail.Link[0].LinkT;

                double mainBarRadius = 12.5;
                if (typeToSizeMap.Count > 0)
                    mainBarRadius = typeToSizeMap.First().Value / 2.0;

                double usableWidth = width - (cover * 2) - (stirrupDia * 2) - (mainBarRadius * 2);
                double usableDepth = depth - (cover * 2) - (stirrupDia * 2) - (mainBarRadius * 2);

                double startX = center.X - (usableWidth / 2.0);
                double startY = center.Y - (usableDepth / 2.0);

                int maxWX = 1, maxWY = 1;
                foreach (var item in detail.MainBarSet)
                {
                    if (item.WX > maxWX) maxWX = item.WX;
                    if (item.WY > maxWY) maxWY = item.WY;
                }

                double stepX = (maxWX > 1) ? usableWidth / (maxWX - 1) : 0;
                double stepY = (maxWY > 1) ? usableDepth / (maxWY - 1) : 0;

                double rebarTopZ = fatherColumn.EndPoint.Z + topOffset;
                double rebarBottomZ = fatherColumn.StartPoint.Z + bottomOffset;

                foreach (var barItem in detail.MainBarSet)
                {
                    double x = startX + ((barItem.WX - 1) * stepX);
                    double y = startY + ((barItem.WY - 1) * stepY);

                    int barSize = 25;
                    if (typeToSizeMap.ContainsKey(barItem.TypeId))
                        barSize = typeToSizeMap[barItem.TypeId];

                    // ★ [수정] 맵에 좌표(Point)와 규격(barSize)을 "함께" 저장
                    barDataMap[barItem.MainBarNum] = (new Point(x, y, rebarBottomZ), barSize);

                    RebarGroup singleBar = new RebarGroup();
                    singleBar.Name = $"SquareMain_{barItem.MainBarNum}";
                    singleBar.Father = fatherColumn;
                    singleBar.Size = barSize.ToString();
                    singleBar.Grade = "SD400";
                    singleBar.RadiusValues.Add(0.0);
                    singleBar.Class = 3;

                    Polygon poly = new Polygon();
                    poly.Points.Add(new Point(x, y, rebarBottomZ));
                    poly.Points.Add(new Point(x, y, rebarTopZ));
                    singleBar.Polygons.Add(poly);

                    singleBar.StartPoint = new Point(x, y, rebarBottomZ);
                    singleBar.EndPoint = new Point(x + 100, y, rebarBottomZ);
                    singleBar.SpacingType = BaseRebarGroup.RebarGroupSpacingTypeEnum.SPACING_TYPE_EXACT_NUMBER;
                    singleBar.Spacings.Add(1.0);

                    singleBar.Insert();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"사각형 주근 에러: {ex.Message}");
            }
            return barDataMap; // ★ [수정] 새 맵 반환
        }

        // 6. 사각형 대근
        // ★ [수정] 매개변수 타입 변경
        private void CreateSquareStirrups(Beam fatherColumn, LayerSetItem layer, TypeSquareDetail detail, Dictionary<int, (Point Point, int Size)> barDataMap)
        {
            try
            {
                if (detail.Link == null || detail.Link.Count == 0) return;

                double bottomZ = fatherColumn.StartPoint.Z;
                double topZ = fatherColumn.EndPoint.Z;
                double cover = layer.ConcreteCover;

                double mainBarRadius = 12.5;
                double stirrupRadius = 5.0;
                double offset = -(mainBarRadius + stirrupRadius); // ★ 음수 offset

                foreach (var linkData in detail.Link)
                {
                    RebarGroup stirrup = new RebarGroup();
                    stirrup.Name = $"Square_Stirrup_{linkData.LinkNum}";
                    stirrup.Father = fatherColumn;
                    stirrup.Size = linkData.LinkT.ToString();
                    stirrup.Grade = "SD400";
                    stirrup.Class = 6;

                    Polygon poly = new Polygon();

                    if (linkData.LinkNum == 0) // 1. 외곽 띠철근 (피복 기준)
                    {
                        double stirrupDia = linkData.LinkT;
                        double halfW = (detail.W1 / 2.0) - cover - (stirrupDia / 2.0);
                        double halfD = (detail.W2 / 2.0) - cover - (stirrupDia / 2.0);
                        Point center = fatherColumn.StartPoint;

                        poly.Points.Add(new Point(center.X - halfW, center.Y - halfD, bottomZ));
                        poly.Points.Add(new Point(center.X + halfW, center.Y - halfD, bottomZ));
                        poly.Points.Add(new Point(center.X + halfW, center.Y + halfD, bottomZ));
                        poly.Points.Add(new Point(center.X - halfW, center.Y + halfD, bottomZ));
                        poly.Points.Add(new Point(center.X - halfW, center.Y - halfD, bottomZ));
                    }
                    else // 2. 내부 띠철근 (주근 맵 기준)
                    {
                        foreach (var barNum in linkData.ConnectedBars)
                        {
                            if (barDataMap.ContainsKey(barNum))
                            {
                                // ★ [수정] 맵에서 좌표(Point)만 꺼냄
                                Point barPoint = barDataMap[barNum].Point;
                                poly.Points.Add(new Point(barPoint.X, barPoint.Y, bottomZ));
                            }
                        }
                        if (poly.Points.Count > 0)
                            poly.Points.Add(poly.Points[0]);
                    }

                    stirrup.Polygons.Add(poly);

                    double bendR = 20.0;
                    foreach (var p in poly.Points)
                    {
                        stirrup.RadiusValues.Add(bendR);

                        if (linkData.LinkNum == 0)
                        {
                            stirrup.OnPlaneOffsets.Add(0.0);
                        }
                        else
                        {
                            stirrup.OnPlaneOffsets.Add(offset); // ★ 음수 offset 적용
                        }
                    }

                    if (poly.Points.Count > 0)
                    {
                        Point firstPoint = (Point)poly.Points[0];
                        stirrup.StartPoint = new Point(firstPoint.X, firstPoint.Y, bottomZ);
                        stirrup.EndPoint = new Point(firstPoint.X, firstPoint.Y, topZ);
                    }

                    stirrup.SpacingType = BaseRebarGroup.RebarGroupSpacingTypeEnum.SPACING_TYPE_TARGET_SPACE;
                    stirrup.Spacings.Add(linkData.LinkS);
                    stirrup.StartHook.Shape = RebarHookData.RebarHookShapeEnum.HOOK_135_DEGREES;
                    stirrup.EndHook.Shape = RebarHookData.RebarHookShapeEnum.HOOK_135_DEGREES;

                    stirrup.Insert();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"사각형 대근 에러: {ex.Message}");
            }
        }

        // ★ [새 함수] 주철근의 "걸림점"을 시각화하는 함수
        // ★ [수정] 매개변수 타입 변경
        private void VisualizeCatchPoints(Beam fatherColumn, Dictionary<int, (Point Point, int Size)> barDataMap)
        {
            try
            {
                Point centerPoint = fatherColumn.StartPoint;

                foreach (var barEntry in barDataMap)
                {
                    // ★ 맵에서 좌표와 규격을 분리
                    Point barPoint = barEntry.Value.Point;
                    int barSize = barEntry.Value.Size;
                    double bottomZ = barPoint.Z;

                    // ★ 실제 철근의 반지름 사용
                    double mainBarRadius = barSize / 2.0;

                    // "걸림점" 좌표 계산
                    double Kx = barPoint.X - (Math.Sign(centerPoint.X - barPoint.X) * mainBarRadius);
                    double Ky = barPoint.Y - (Math.Sign(centerPoint.Y - barPoint.Y) * mainBarRadius);

                    ControlPoint cp = new ControlPoint(new Point(Kx, Ky, bottomZ));
                    cp.Insert();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"'걸림점' 시각화 에러: {ex.Message}");
            }
        }
    }


    // --- JSON 데이터용 보조 클래스들 (수정 없음) ---

    public class RootColumnData
    {
        [JsonProperty("Sign")] public string Sign { get; set; }
        [JsonProperty("Layerset")] public List<LayerSetItem> Layerset { get; set; }
    }
    public class LayerSetItem
    {
        [JsonProperty("Layer")] public int Layer { get; set; }
        [JsonProperty("ConcreteCover")] public double ConcreteCover { get; set; }
        [JsonProperty("ColumnType")] public string ColumnType { get; set; }
        [JsonProperty("TypeCircleDetail")] public TypeCircleDetail TypeCircleDetail { get; set; }
        [JsonProperty("TypeSquareDetail")] public TypeSquareDetail TypeSquareDetail { get; set; }
    }
    public class TypeCircleDetail
    {
        [JsonProperty("Diameter")] public double Diameter { get; set; }
        [JsonProperty("MainBarSetN")] public int MainBarSetN { get; set; }
        [JsonProperty("MainLinkT")] public int MainLinkT { get; set; }
        [JsonProperty("MainLinkS")] public double MainLinkS { get; set; }
        [JsonProperty("MainBarType")]
        public List<Dictionary<string, MainBarTypeData>> MainBarTypeList { get; set; }
        [JsonProperty("MainBarSet")]
        public List<MainBarSetItem> MainBarSet { get; set; }
    }
    public class TypeSquareDetail
    {
        [JsonProperty("W1")] public double W1 { get; set; }
        [JsonProperty("W2")] public double W2 { get; set; }
        [JsonProperty("MainBarSetN")] public int MainBarSetN { get; set; }
        [JsonProperty("MainBarType")]
        public List<Dictionary<string, MainBarTypeData>> MainBarTypeList { get; set; }
        [JsonProperty("MainBarSet")] public List<MainBarSetItem> MainBarSet { get; set; }
        [JsonProperty("LinkN")] public int LinkN { get; set; }
        [JsonProperty("Link")] public List<SquareLinkItem> Link { get; set; }
    }
    public class SquareLinkItem
    {
        [JsonProperty("LinkNum")] public int LinkNum { get; set; }
        [JsonProperty("LinkT")] public int LinkT { get; set; }
        [JsonProperty("LinkS")] public double LinkS { get; set; }
        [JsonProperty("ConnectedBars")] public List<int> ConnectedBars { get; set; }
    }
    public class MainBarTypeData
    {
        [JsonProperty("MainBarT")] public int MainBarT { get; set; }
    }
    public class MainBarSetItem
    {
        [JsonProperty("MainBarNum")] public int MainBarNum { get; set; }
        [JsonProperty("MainBarType")] public string TypeId { get; set; }
        [JsonProperty("WX")] public int WX { get; set; }
        [JsonProperty("WY")] public int WY { get; set; }
    }
}