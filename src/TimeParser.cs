using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace GlassPerch
{
    public class ParsedTime
    {
        public DateTime Due;
        public string Text;
        public bool HasTime;
        public bool HasDate;
        public bool Ok;
    }

    public static class TimeParser
    {
        private static readonly string[] MonthShort = { "", "янв", "фев", "мар", "апр", "мая", "июн", "июл", "авг", "сен", "окт", "ноя", "дек" };
        private static readonly string[] MonthFull = { "", "января", "февраля", "марта", "апреля", "мая", "июня", "июля", "августа", "сентября", "октября", "ноября", "декабря" };
        private static readonly string[] DayShort = { "вс", "пн", "вт", "ср", "чт", "пт", "сб" };
        private static readonly string[] DayFull = { "воскресенье", "понедельник", "вторник", "среда", "четверг", "пятница", "суббота" };

        public static string FormatDateShort(DateTime d) { return d.Day + " " + MonthShort[d.Month]; }
        public static string FormatDateLong(DateTime d) { return d.Day + " " + MonthFull[d.Month]; }
        public static string FormatDayShort(DateTime d) { return DayShort[(int)d.DayOfWeek]; }
        public static string FormatDayFull(DateTime d) { return DayFull[(int)d.DayOfWeek]; }
        public static string FormatTime(DateTime d) { return string.Format("{0:00}:{1:00}", d.Hour, d.Minute); }

        public static string FormatRelative(DateTime due, DateTime now)
        {
            DateTime today = now.Date;
            int diff = (int)(due.Date - today).TotalDays;
            string day;
            if (diff == 0) day = "сегодня";
            else if (diff == 1) day = "завтра";
            else if (diff == 2) day = "послезавтра";
            else if (diff == -1) day = "вчера";
            else day = (diff > -7 && diff < 7) ? DayShort[(int)due.DayOfWeek] + ", " + FormatDateShort(due) : FormatDateShort(due);
            return day + " в " + FormatTime(due);
        }

        // Parses a Russian/English phrase such as "позвонить маме завтра в 9:30" or "tea in 5 min".
        // baseDate is the day picked in the calendar (or today).
        public static ParsedTime Parse(string input, DateTime now, DateTime baseDate, bool allowDateOnly)
        {
            ParsedTime res = new ParsedTime();
            if (string.IsNullOrWhiteSpace(input)) return res;
            string original = input.Trim();
            string work = original;

            int relMin = -1;
            int hour = -1, minute = 0;
            int dayOverride = 999; // 0 today, 1 tomorrow, 2 day after, weekday index otherwise offset handled later
            int weekday = -1;
            bool hasExplicitTime = false;
            bool hasDayWord = false;
            bool pm = false, am = false, evening = false, morning = false, dayTime = false, night = false;

            // "через N минут / часов / секунд", "через полчаса", "in 5 min"
            Match m = Regex.Match(work, @"(?i)(?:через|in)\s+(полчаса|пол\s*часа|час|(\d+)\s*(минут[а-яё]*|мин[а-яё]*|м|min(?:ute)?s?|час[а-яё]*|ч|h(?:our)?s?|секунд[а-яё]*|сек[а-яё]*|s))");
            if (m.Success)
            {
                string val = m.Groups[1].Value.ToLowerInvariant();
                if (val.StartsWith("пол")) relMin = 30;
                else if (val == "час") relMin = 60;
                else
                {
                    int n = int.Parse(m.Groups[2].Value);
                    string unit = m.Groups[3].Value.ToLowerInvariant();
                    if (unit.StartsWith("ч") || unit.StartsWith("h")) relMin = n * 60;
                    else if (unit.StartsWith("с") || unit.StartsWith("s")) relMin = 0; // handled below as seconds
                    else relMin = n;
                    if (unit.StartsWith("с") || unit.StartsWith("s"))
                    {
                        work = Remove(work, m.Index, m.Length);
                        DateTime dueSec = now.AddSeconds(n);
                        res.Due = dueSec; res.HasTime = true; res.HasDate = true; res.Ok = true;
                        res.Text = CleanText(work);
                        return res;
                    }
                }
                work = Remove(work, m.Index, m.Length);
            }

            // Day words
            m = Regex.Match(work, @"(?i)(?<![а-яёa-z])(послезавтра|завтра|сегодня|today|tomorrow)(?![а-яёa-z])");
            if (m.Success)
            {
                string w = m.Groups[1].Value.ToLowerInvariant();
                if (w == "сегодня" || w == "today") dayOverride = 0;
                else if (w == "завтра" || w == "tomorrow") dayOverride = 1;
                else dayOverride = 2;
                hasDayWord = true;
                work = Remove(work, m.Index, m.Length);
            }
            if (!hasDayWord)
            {
                m = Regex.Match(work, @"(?i)(?<![а-яёa-z])(понедельник[а-яё]*|вторник[а-яё]*|сред[а-яё]*|четверг[а-яё]*|пятниц[а-яё]*|суббот[а-яё]*|воскресень[а-яё]*|пн|вт|ср|чт|пт|сб|вс|monday|tuesday|wednesday|thursday|friday|saturday|sunday|mon|tue|wed|thu|fri|sat|sun)(?![а-яёa-z])");
                if (m.Success)
                {
                    string w = m.Groups[1].Value.ToLowerInvariant();
                    weekday = WeekdayFromWord(w);
                    if (weekday >= 0)
                    {
                        hasDayWord = true;
                        work = Remove(work, m.Index, m.Length);
                    }
                }
            }

            // Time: 18:30 / 9.05 / "в 18" / "6pm" / "в 6 вечера"
            m = Regex.Match(work, @"(?i)(?<![0-9])(\d{1,2})[:.](\d{2})(?![0-9])");
            if (m.Success)
            {
                int hh = int.Parse(m.Groups[1].Value), mm = int.Parse(m.Groups[2].Value);
                if (hh <= 23 && mm <= 59) { hour = hh; minute = mm; hasExplicitTime = true; work = Remove(work, m.Index, m.Length); }
            }
            if (!hasExplicitTime)
            {
                m = Regex.Match(work, @"(?i)(?<![а-яёa-z0-9])(\d{1,2})\s*(am|pm|a\.m\.|p\.m\.|утра|вечера|дня|ночи)(?![а-яёa-z])");
                if (m.Success)
                {
                    int hh = int.Parse(m.Groups[1].Value);
                    string suf = m.Groups[2].Value.ToLowerInvariant();
                    if (suf.StartsWith("p") || suf.StartsWith("веч")) pm = true;
                    else if (suf.StartsWith("утр")) morning = true;
                    else if (suf.StartsWith("дн")) dayTime = true;
                    else if (suf.StartsWith("ноч")) night = true;
                    else am = true;
                    if (hh >= 1 && hh <= 12) { hour = hh % 12; minute = 0; hasExplicitTime = true; work = Remove(work, m.Index, m.Length); }
                }
            }
            if (!hasExplicitTime)
            {
                m = Regex.Match(work, @"(?i)(?<![а-яёa-z])(?:в|к|во|at|@)\s+(\d{1,2})(?![0-9:.])(?![а-яёa-z])");
                if (m.Success)
                {
                    int hh = int.Parse(m.Groups[1].Value);
                    if (hh <= 23) { hour = hh; minute = 0; hasExplicitTime = true; work = Remove(work, m.Index, m.Length); }
                }
            }
            // period words like "вечером" / "утром" without an hour
            if (!hasExplicitTime)
            {
                m = Regex.Match(work, @"(?i)(?<![а-яёa-z])(вечером|утром|днём|днем|ночью|tonight)(?![а-яёa-z])");
                if (m.Success)
                {
                    string w = m.Groups[1].Value.ToLowerInvariant();
                    if (w.StartsWith("веч") || w == "tonight") { hour = 19; }
                    else if (w.StartsWith("утр")) hour = 9;
                    else if (w.StartsWith("дн") || w.StartsWith("дн")) hour = 13;
                    else hour = 22;
                    minute = 0; hasExplicitTime = true;
                    work = Remove(work, m.Index, m.Length);
                }
            }

            if (hasExplicitTime)
            {
                if (hour >= 1 && hour <= 12)
                {
                    if (pm || evening) { if (hour < 12) hour += 12; }
                    else if (dayTime) { if (hour < 12 && hour != 12) { if (hour < 5) hour += 12; } }
                    else if (morning || am) { if (hour == 12) hour = 0; }
                    else if (night) { if (hour == 12) hour = 0; else if (hour < 12 && hour >= 5) hour += 12; }
                    else if (hour < 8) { /* bare "в 6" in the evening context: keep as written */ }
                }
                if (pm && hour < 12) hour += 12;
            }

            // Compute date
            DateTime date;
            if (dayOverride != 999) date = now.Date.AddDays(dayOverride);
            else if (weekday >= 0) date = now.Date;
            else date = baseDate.Date;

            DateTime due;
            if (relMin >= 0)
            {
                due = now.AddMinutes(relMin);
                due = due.AddMilliseconds(-due.Millisecond);
                res.Due = due; res.HasTime = true; res.HasDate = true; res.Ok = true;
                res.Text = CleanText(work);
                return res;
            }

            if (hasExplicitTime)
            {
                due = date.AddHours(hour).AddMinutes(minute);
                if (weekday >= 0)
                {
                    int delta = ((weekday - (int)now.DayOfWeek) + 7) % 7;
                    due = due.AddDays(delta);
                    if (due <= now) due = due.AddDays(7);
                }
                else if (!hasDayWord && due <= now)
                {
                    due = due.AddDays(1);
                }
                res.Due = due; res.HasTime = true; res.HasDate = true; res.Ok = true;
                res.Text = CleanText(work);
                return res;
            }

            if (hasDayWord || allowDateOnly)
            {
                if (weekday >= 0)
                {
                    int delta = ((weekday - (int)now.DayOfWeek) + 7) % 7;
                    date = now.Date.AddDays(delta);
                }
                if (hasDayWord || weekday >= 0)
                {
                    res.Due = (allowDateOnly && !hasDayWord && weekday < 0) ? baseDate.Date : date;
                    if (!allowDateOnly) res.Due = date.AddHours(9);
                    res.HasTime = false; res.HasDate = true; res.Ok = true;
                    res.Text = CleanText(work);
                    return res;
                }
            }
            return res;
        }

        private static int WeekdayFromWord(string w)
        {
            if (w.StartsWith("пн") || w.StartsWith("пон") || w.StartsWith("mon")) return 1;
            if (w.StartsWith("вт") || w.StartsWith("втор") || w.StartsWith("tue")) return 2;
            if (w.StartsWith("ср") || w.StartsWith("сред") || w.StartsWith("wed")) return 3;
            if (w.StartsWith("чт") || w.StartsWith("чет") || w.StartsWith("thu")) return 4;
            if (w.StartsWith("пт") || w.StartsWith("пят") || w.StartsWith("fri")) return 5;
            if (w.StartsWith("сб") || w.StartsWith("суб") || w.StartsWith("sat")) return 6;
            if (w.StartsWith("вс") || w.StartsWith("вос") || w.StartsWith("sun")) return 0;
            return -1;
        }

        private static string Remove(string s, int index, int length)
        {
            return (s.Substring(0, index) + " " + s.Substring(index + length));
        }

        public static string CleanText(string s)
        {
            s = Regex.Replace(s, @"\s+", " ").Trim();
            s = Regex.Replace(s, @"^(?:(?:в|во|к|на|at|on|by)(?:\s+|$))+", "", RegexOptions.IgnoreCase).Trim();
            s = Regex.Replace(s, @"(?:(?:^|\s+)(?:в|во|к|на|at|on|by))+$", "", RegexOptions.IgnoreCase).Trim();
            s = s.Trim(' ', ',', '.', ';', '-', ':', '@');
            if (string.IsNullOrEmpty(s)) s = "Напоминание";
            return s;
        }
    }
}
