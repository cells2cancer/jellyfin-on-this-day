using Jellyfin.Plugin.OnThisDay;
using Xunit;

namespace Jellyfin.Plugin.OnThisDay.Tests;

public class DateRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 30);
    private static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    [Theory]
    [InlineData("/videos/2015-12-30 Christmas at home.mp4", 2015, 12, 30)]
    [InlineData("/videos/2015.12.30.mp4", 2015, 12, 30)]
    [InlineData("/videos/Trip 2015_12_30.mkv", 2015, 12, 30)]
    [InlineData("/videos/VID_20151230_101500.mp4", 2015, 12, 30)]
    [InlineData("/videos/20151230101500.mp4", 2015, 12, 30)]
    [InlineData("/videos/PXL_20211230_184501123.mp4", 2021, 12, 30)]
    [InlineData(@"D:\Home Videos\1998-07-04 Lake.avi", 1998, 7, 4)]
    [InlineData("/videos/Dec 30 2015 sledding.mp4", 2015, 12, 30)]
    [InlineData("/videos/December 30th, 2015.mp4", 2015, 12, 30)]
    [InlineData("/videos/30 Dec 2015.mp4", 2015, 12, 30)]
    [InlineData("/videos/4th of July 1999.mp4", 1999, 7, 4)]
    [InlineData("/videos/12-30-2015 Zoo.mp4", 2015, 12, 30)]
    [InlineData("/videos/30-12-2015 Zoo.mp4", 2015, 12, 30)]
    public void FromFileName_reads_dates(string path, int year, int month, int day)
    {
        Assert.Equal(new DateOnly(year, month, day), DateRules.FromFileName(path, Today, true));
    }

    [Theory]
    [InlineData("/videos/Birthday.mp4")]
    [InlineData("/videos/Christmas 2015.mp4")]
    [InlineData("/videos/MVI_0042.MP4")]
    [InlineData("/videos/1080p clip.mp4")]
    [InlineData("/videos/2015-13-40.mp4")]
    [InlineData("/videos/2015-02-30.mp4")]
    [InlineData("/videos/2031-01-01 from the future.mp4")]
    [InlineData("/videos/Marathon 12 2015.mp4")]
    [InlineData("")]
    [InlineData(null)]
    public void FromFileName_ignores_names_without_a_full_date(string? path)
    {
        Assert.Null(DateRules.FromFileName(path, Today, true));
    }

    [Fact]
    public void FromFileName_reads_an_unclear_date_the_way_the_server_writes_dates()
    {
        Assert.Equal(new DateOnly(2015, 3, 4), DateRules.FromFileName("/v/03-04-2015.mp4", Today, true));
        Assert.Equal(new DateOnly(2015, 4, 3), DateRules.FromFileName("/v/03-04-2015.mp4", Today, false));
    }

    [Fact]
    public void FromFolderName_reads_the_folder_the_file_is_in()
    {
        Assert.Equal(new DateOnly(2000, 12, 30), DateRules.FromFolderName("/videos/2000-12-30 Wedding/clip one.mp4", Today, true));
        Assert.Equal(new DateOnly(2000, 12, 30), DateRules.FromFolderName(@"D:\Videos\2000-12-30 Wedding\clip one.mp4", Today, true));
        Assert.Null(DateRules.FromFolderName("/videos/Wedding/2000-12-30.mp4", Today, true));
        Assert.Null(DateRules.FromFolderName("clip.mp4", Today, true));
    }

    [Fact]
    public void A_release_date_saved_as_midnight_utc_keeps_its_day()
    {
        var stored = new DateTime(1996, 12, 30, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateOnly(1996, 12, 30), DateRules.FromStoredDate(stored, NewYork, true));
        Assert.Equal(new DateOnly(1996, 12, 30), DateRules.FromStoredDate(DateTime.SpecifyKind(stored, DateTimeKind.Unspecified), NewYork, true));
    }

    [Fact]
    public void A_release_date_saved_as_local_midnight_keeps_its_day()
    {
        // Midnight in New York on December 30, 1996 is 05:00 UTC.
        var stored = new DateTime(1996, 12, 30, 5, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateOnly(1996, 12, 30), DateRules.FromStoredDate(stored, NewYork, true));
    }

    [Fact]
    public void A_time_stamped_into_a_file_is_not_a_release_date()
    {
        var stamped = new DateTime(2019, 12, 30, 18, 23, 11, DateTimeKind.Utc);
        Assert.Null(DateRules.FromStoredDate(stamped, NewYork, true));
    }

    [Fact]
    public void A_recording_time_is_read_in_the_servers_time_zone()
    {
        // 02:30 UTC on December 31 is still the evening of December 30 in New York.
        var recorded = new DateTime(2012, 12, 31, 2, 30, 12, DateTimeKind.Utc);
        Assert.Equal(new DateOnly(2012, 12, 30), DateRules.FromStoredDate(recorded, NewYork, false));
    }

    [Fact]
    public void Missing_and_empty_dates_give_nothing()
    {
        Assert.Null(DateRules.FromStoredDate(null, NewYork, false));
        Assert.Null(DateRules.FromStoredDate(DateTime.MinValue, NewYork, false));
        Assert.Null(DateRules.FromFileTime(DateTime.MinValue, NewYork));
    }

    [Fact]
    public void FromFileTime_uses_the_servers_time_zone()
    {
        var modified = new DateTime(2008, 12, 30, 17, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateOnly(2008, 12, 30), DateRules.FromFileTime(modified, NewYork));
    }

    [Fact]
    public void IsOnThisDay_matches_the_same_month_and_day_in_earlier_years_only()
    {
        Assert.True(DateRules.IsOnThisDay(new DateOnly(1996, 12, 30), Today));
        Assert.True(DateRules.IsOnThisDay(new DateOnly(2025, 12, 30), Today));
        Assert.False(DateRules.IsOnThisDay(new DateOnly(2026, 12, 30), Today));
        Assert.False(DateRules.IsOnThisDay(new DateOnly(1996, 12, 29), Today));
        Assert.False(DateRules.IsOnThisDay(new DateOnly(1996, 11, 30), Today));
    }

    [Fact]
    public void Leap_day_titles_show_on_february_28_when_the_year_has_no_leap_day()
    {
        var leapDay = new DateOnly(2016, 2, 29);
        Assert.True(DateRules.IsOnThisDay(leapDay, new DateOnly(2027, 2, 28)));
        Assert.False(DateRules.IsOnThisDay(leapDay, new DateOnly(2028, 2, 28)));
        Assert.True(DateRules.IsOnThisDay(leapDay, new DateOnly(2028, 2, 29)));
    }

    [Fact]
    public void YearsAgoLabel_reads_naturally()
    {
        Assert.Equal("1 year ago", DateRules.YearsAgoLabel(1));
        Assert.Equal("30 years ago", DateRules.YearsAgoLabel(30));
    }
}
