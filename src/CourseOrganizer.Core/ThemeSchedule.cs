namespace CourseOrganizer.Core;
public static class ThemeSchedule
{
    public static bool IsLight(TimeSpan time, int sunrise, int sunset)
    {
        if (sunrise is < 0 or >= 1440 || sunset is < 0 or >= 1440 || sunrise == sunset)
        { sunrise = 420; sunset = 1140; }
        int minute = (int)time.TotalMinutes;
        return sunrise < sunset ? minute >= sunrise && minute < sunset
                                : minute >= sunrise || minute < sunset;
    }
}
