using System;
using System.Windows.Forms;

namespace ConsoleApp1  // ★ 중요: Form1.cs에 있는 namespace와 똑같이 맞춰주세요!
{
    static class Program
    {
        /// <summary>
        /// 해당 애플리케이션의 주 진입점입니다.
        /// </summary>
        [STAThread] // Tekla API와 연동하려면 이 태그가 꼭 필요합니다.
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // 여기서 Form1을 실행시킵니다.
            Application.Run(new Form1());
        }
    }
}