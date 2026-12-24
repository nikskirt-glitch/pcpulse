using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PCPulse.UI
{
    /// <summary>История обновлений. Открывается из «О программе» на всё окно.</summary>
    public class UpdatesPage : PageBase
    {
        public UpdatesPage(MainWindow m) : base(m)
        {
            var back = Ui.Button("←", () => Main.Go("about"), false, L.T("Назад", "Back"));
            back.FontSize = 18; back.Width = 46; back.Height = 40; back.Padding = new Thickness(0); back.HorizontalContentAlignment = HorizontalAlignment.Center;
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
            head.Children.Add(back);
            var t = Ui.H1(L.T("Обновления", "Updates")); t.Margin = new Thickness(14, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(t);

            Border Release(string version, string name, string date, params string[] items) => Ui.Card(Ui.Stack(
                Ui.Text(version + " · " + name, 19, "Text", true), date == null ? null : Ui.Muted(date, 12, 2, 8),
                Ui.Text(string.Join("\n", items.Select(x => "•  " + x)), 13.5)), 22);

            var list = Ui.Stack(
                Release("1.0.1", L.T("Новогоднее обновление", "New Year update"), L.T("Декабрь 2026", "December 2026"),
                    L.T("Новый «стеклянный» дизайн и его отдельные настройки", "New glass design with its own settings"),
                    L.T("Два стиля: новогодний красно-зелёный и фиолетовый. Смена стиля — после перезапуска", "Two styles: New Year red-green and purple. Switching needs a restart"),
                    L.T("Снег, гирлянда с игрушками и сугробы, которые разгребаются мышкой", "Snow, a garland with toys and snowdrifts you can brush away"),
                    L.T("Новые логотипы и шрифт, настройка размера интерфейса", "New logos and font, adjustable interface size"),
                    L.T("Советы по уровню графики в «Подходит ли мой ПК?»", "Graphics preset advice in “Can my PC run it?”"),
                    L.T("Эта страница с обновлениями", "This updates page"),
                    L.T("Исправлено: при сворачивании программа пропадала с панели задач, будто закрылась", "Fixed: minimizing removed the app from the taskbar as if it had quit"),
                    L.T("Плавное скрытие в трей и возврат из него", "Smooth hide to tray and back")),
                Release("1.0.0", L.T("Первая версия", "First release"), L.T("Декабрь 2026", "December 2026"),
                    L.T("Мониторинг компьютера и диспетчер задач", "PC monitoring and task manager"),
                    L.T("Определение игр, запись сессий, история и анализ", "Game detection, session recording, history and analysis"),
                    L.T("«Подходит ли мой ПК?» и «Итоги года»", "“Can my PC run it?” and “Year in review”")));
            list.MaxWidth = 760; list.HorizontalAlignment = HorizontalAlignment.Left;

            var body = new DockPanel();
            DockPanel.SetDock(head, Dock.Top); body.Children.Add(head);
            body.Children.Add(Ui.Scroll(list));
            Content = body;
        }
    }
}
