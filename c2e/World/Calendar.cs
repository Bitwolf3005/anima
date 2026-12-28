namespace Anima.C2E.World;

/// <summary>The calendar, World +0x7AA8 seasons, +0x7AAC days per season, +0x7AB0 minutes per day, +0x7AB4 days per
/// year: World::Init @0051D940 sets 4, 3, 20, 12; World::DoRefreshFromGameVariables @00520F20 takes
/// engine_LengthOfDayInMinutes, engine_LengthOfSeasonInDays and engine_NumberOfSeasons (DS's bootstrap: 20, 4, 4)
/// when not 0, and days per year = days per season × seasons only if neither length was 0. Saved by World::Write.</summary>
public sealed class Calendar
{
    public int Seasons = 4, DaysPerSeason = 3, DayMinutes = 20, DaysPerYear = 12;
    /// <summary>1000 / App::GetWorldTickInterval() (50 ms).</summary>
    const uint TicksPerSecond = 1000 / 50;
    public static readonly string[] SeasonNames = { "spring", "summer", "autumn", "winter" };

    /// <summary>World::GetSeason @005203A0 (SEAN, HIST SEAN): season k when year·k/seasons &lt;= the tick within the
    /// year &lt; year·(k+1)/seasons; 0 if none (unsigned 32-bit arithmetic as DS).</summary>
    public int Season(uint wtik)
    {
        uint year = TicksPerSecond * (uint)DaysPerYear * (uint)DayMinutes * 60;
        if (year == 0) return 0;
        uint u = wtik % year, s = (uint)Seasons, acc = year * s;
        for (int k = Seasons; k != 0; k--, acc -= year)
            if (u < acc / s && (acc - year) / s <= u) return k - 1;
        return 0;
    }
    /// <summary>World::GetTimeOfDay @005202B0 (HIST TIME): the day in five parts, 0..4.</summary>
    public int TimeOfDay(uint wtik)
    {
        uint day = TicksPerSecond * (uint)DayMinutes * 60;
        if (day == 0) return 0;
        uint u = wtik % day, acc = day * 5;
        int k = 5;
        while (acc / 5 <= u || u < (acc - day) / 5) { acc -= day; if (--k == 0) return 0; }
        return k - 1;
    }
    /// <summary>World::GetYearsElapsed @00520350 (HIST YEAR).</summary>
    public int YearsElapsed(uint wtik)
    {
        uint year = TicksPerSecond * (uint)DaysPerYear * (uint)DayMinutes * 60;
        return year == 0 ? 0 : (int)(wtik / year);
    }
    /// <summary>World::GetDayInSeason @00520440 (HIST DATE).</summary>
    public int DayInSeason(uint wtik)
    {
        ulong season = (ulong)(TicksPerSecond * (uint)DayMinutes * (uint)DaysPerSeason * 60);
        if (season == 0 || DaysPerSeason == 0) return 0;
        return (int)(wtik % season / (season / (uint)DaysPerSeason));
    }

    /// <summary>The calendar part of World::DoRefreshFromGameVariables @00520F20 (lengths of 0 leave the field).</summary>
    public void Refresh(int dayMinutes, int daysPerSeason, int seasons)
    {
        bool zero = false;
        if (dayMinutes == 0) zero = true; else DayMinutes = dayMinutes;
        if (daysPerSeason == 0) zero = true; else DaysPerSeason = daysPerSeason;
        if (seasons != 0) { Seasons = seasons; if (!zero) DaysPerYear = DaysPerSeason * seasons; }
    }
}
