using System;
using System.Collections.Generic;
using System.Windows;

namespace GlassPerch
{
    public interface ITab
    {
        FrameworkElement View { get; }
        void OnActivated();
        void OnDeactivated();
    }

    public class SectionDef
    {
        public string Id;
        public string Title;
        public string Glyph;
        public Func<IslandWindow, ITab> Factory;
        public bool IsSettings;
    }

    public static class Sections
    {
        public static readonly List<SectionDef> Defs = Create();

        private static List<SectionDef> Create()
        {
            List<SectionDef> l = new List<SectionDef>();
            l.Add(new SectionDef { Id = "music", Title = "Музыка", Glyph = "\uE8D6", Factory = delegate(IslandWindow w) { return new MusicTab(w, w.Media); } });
            l.Add(new SectionDef { Id = "search", Title = "Поиск", Glyph = "\uE721", Factory = delegate(IslandWindow w) { return new SearchTab(w); } });
            l.Add(new SectionDef { Id = "calendar", Title = "Календарь", Glyph = "\uE787", Factory = delegate(IslandWindow w) { return new CalendarTab(w, w.Reminders); } });
            l.Add(new SectionDef { Id = "todo", Title = "Задачи", Glyph = "\uE73A", Factory = delegate(IslandWindow w) { return new TodoTab(w, w.Todo); } });
            l.Add(new SectionDef { Id = "notes", Title = "Заметки", Glyph = "\uE70B", Factory = delegate(IslandWindow w) { return new NotesTab(w); } });
            l.Add(new SectionDef { Id = "shelf", Title = "Полка файлов", Glyph = "\uE896", Factory = delegate(IslandWindow w) { return new ShelfTab(w, w.Shelf); } });
            l.Add(new SectionDef { Id = "clipboard", Title = "Буфер обмена", Glyph = "\uE77F", Factory = delegate(IslandWindow w) { return new ClipboardTab(w, w.Clipboard); } });
            l.Add(new SectionDef { Id = "widgets", Title = "Виджеты", Glyph = "\uE8A9", Factory = delegate(IslandWindow w) { return new WidgetsTab(w); } });
            l.Add(new SectionDef { Id = "controls", Title = "Быстрые действия", Glyph = "\uE9E9", Factory = delegate(IslandWindow w) { return new ControlsTab(w); } });
            l.Add(new SectionDef { Id = "processes", Title = "Диспетчер задач", Glyph = "\uE9D9", Factory = delegate(IslandWindow w) { return new ProcessesTab(w); } });
            l.Add(new SectionDef { Id = "screentime", Title = "Экранное время", Glyph = "\uE823", Factory = delegate(IslandWindow w) { return new ScreenTimeTab(w, w.ScreenTime); } });
            l.Add(new SectionDef { Id = "settings", Title = "Настройки", Glyph = "\uE713", Factory = delegate(IslandWindow w) { return new SettingsTab(w, w.App); }, IsSettings = true });
            return l;
        }

        public static SectionDef Find(string id)
        {
            foreach (SectionDef d in Defs) if (d.Id == id) return d;
            return null;
        }
    }
}
