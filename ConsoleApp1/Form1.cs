using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Tekla.Structures.Model; // Beam 객체 사용을 위해 필수

namespace ConsoleApp1
{
    public partial class Form1 : Form
    {
        // 나중에 철근을 넣기 위해 선택된 기둥들을 저장해 둘 변수
        private List<Beam> _targetColumns = new List<Beam>();

        public Form1()
        {
            InitializeComponent();
        }

        private void btnRun_Click(object sender, EventArgs e)
        {
            try
            {
                // 1. Tekla 연결 확인
                Model myModel = new Model();
                if (!myModel.GetConnectionStatus())
                {
                    MessageBox.Show("Tekla Structures가 실행 중이지 않습니다.");
                    return;
                }

                // 2. JSON 파일 경로 설정
                // (실제 파일이 있는 경로로 꼭 수정해주세요!)
                string jsonPath = @"C:\Users\jihoo\Desktop\스리랑카 일람\예시.json";

                // 만약 파일이 없으면 경고
                if (!System.IO.File.Exists(jsonPath))
                {
                    MessageBox.Show($"파일을 찾을 수 없습니다:\n{jsonPath}");
                    return;
                }

                // 3. 로직 클래스 호출 (ColumnLogic)
                ColumnLogic logic = new ColumnLogic();

                // 로직 실행 (기둥 + 철근 생성)
                logic.CreateColumns(myModel, jsonPath);

                MessageBox.Show("기둥 및 철근 생성이 완료되었습니다!");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"생성 중 오류 발생:\n{ex.Message}");
            }
        }

        // ★ 디자인 창에서 'btnselcol' 버튼과 연결되어야 하는 함수
        private void btnselcol_Click(object sender, EventArgs e)
        {
            try
            {
                // 1. 우리가 만든 로직 클래스 가져오기
                GetSelectedColumns logic = new GetSelectedColumns();

                // 2. 선택된 객체 중 수직 기둥만 걸러내기
                _targetColumns = logic.FilterVerticalColumns();

                // 3. 결과 처리
                if (_targetColumns.Count > 0)
                {
                    string resultMsg = $"{_targetColumns.Count}개";

                    // 팝업창 띄우기
                    MessageBox.Show($"성공! 총 {_targetColumns.Count}개의 기둥을 찾았습니다.");

                    // ★ [텍스트박스 자동 채우기]
                    // 이름을 모르므로 화면에 있는 모든 텍스트박스에 개수를 적습니다.
                    foreach (Control c in this.Controls)
                    {
                        if (c is TextBox)
                        {
                            c.Text = resultMsg;
                        }
                    }
                }
                else
                {
                    MessageBox.Show("선택된 기둥이 없습니다.\nTekla 모델에서 기둥을 드래그하여 선택한 뒤 다시 눌러주세요.");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"오류 발생: {ex.Message}");
            }
        }
    }
}