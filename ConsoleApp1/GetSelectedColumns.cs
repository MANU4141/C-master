using System;
using System.Collections.Generic;
using Tekla.Structures.Model;
using Tekla.Structures.Geometry3d;
// using Tekla.Structures.Model.UI; // 이 줄을 지우거나 주석 처리해도 됩니다 (충돌 방지)

namespace ConsoleApp1
{
    internal class GetSelectedColumns
    {
        public List<Beam> FilterVerticalColumns()
        {
            List<Beam> columnList = new List<Beam>();

            try
            {
                // ★★★ [수정됨] 명시적으로 UI 쪽 클래스임을 지정 ★★★
                Tekla.Structures.Model.UI.ModelObjectSelector selector = new Tekla.Structures.Model.UI.ModelObjectSelector();

                ModelObjectEnumerator myEnum = selector.GetSelectedObjects();

                while (myEnum.MoveNext())
                {
                    ModelObject obj = myEnum.Current;

                    if (obj is Beam beam)
                    {
                        if (IsVertical(beam))
                        {
                            columnList.Add(beam);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Windows.Forms.MessageBox.Show("기둥 필터링 중 오류: " + ex.Message);
            }

            return columnList;
        }

        private bool IsVertical(Beam beam)
        {
            Point start = beam.StartPoint;
            Point end = beam.EndPoint;

            double diffX = Math.Abs(start.X - end.X);
            double diffY = Math.Abs(start.Y - end.Y);
            double diffZ = Math.Abs(start.Z - end.Z);

            // 수평 이동량은 거의 없고, 높이 차이는 있어야 함
            return (diffX < 1.0 && diffY < 1.0 && diffZ > 1.0);
        }
    }
}