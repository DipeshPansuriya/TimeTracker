using TimeTracker.Core;

namespace TimeTracker.Core.Tests;

public class ActivityInputLimitsTests
{
    [Fact]
    public void OrdinaryInputIsAccepted()
        => Assert.Null(ActivityInputLimits.Check("Fix the report", "Contoso", "Looked at the query, tuned it.\nDone."));

    [Fact]
    public void OmittedFieldsAreAccepted()
        => Assert.Null(ActivityInputLimits.Check(null, null, null));

    [Fact]
    public void ATitleOverTheLimitIsRejected()
        => Assert.Contains("title", ActivityInputLimits.Check(new string('a', 201), null, null)!, StringComparison.Ordinal);

    [Fact]
    public void ATitleAtTheLimitIsAccepted()
        => Assert.Null(ActivityInputLimits.Check(new string('a', 200), null, null));

    [Fact]
    public void ACustomerOverTheLimitIsRejected()
        => Assert.Contains("customer", ActivityInputLimits.Check("t", new string('a', 101), null)!, StringComparison.Ordinal);

    [Fact]
    public void ADescriptionOverTheLimitIsRejected()
        => Assert.Contains("description", ActivityInputLimits.Check("t", null, new string('a', 2001))!, StringComparison.Ordinal);

    [Theory]
    [InlineData("line one\nline two")]
    [InlineData("tab\there")]
    [InlineData("bell\a")]
    public void ControlCharactersInATitleAreRejected(string title)
        => Assert.NotNull(ActivityInputLimits.Check(title, null, null));

    [Fact]
    public void ControlCharactersInACustomerAreRejected()
        => Assert.NotNull(ActivityInputLimits.Check("t", "Con\ntoso", null));

    [Fact]
    public void ADescriptionMayHaveNewlinesAndTabsButNotOtherControlCharacters()
    {
        Assert.Null(ActivityInputLimits.Check("t", null, "a\r\nb\tc"));
        Assert.NotNull(ActivityInputLimits.Check("t", null, "a\0b"));
    }
}
