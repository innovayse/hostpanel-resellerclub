using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Infrastructure.Json;

/// <summary>Reading an answer: what is a failure, where its sentence is, and what is not JSON at all.</summary>
public sealed class ResellerClubReplyReaderTests
{
    /// <summary>An answer with no error status is not a failure and has no sentence.</summary>
    [Fact]
    public void Read_AnswerWithoutAnErrorStatus_IsNotAFailure()
    {
        var reply = ResellerClubReplyReader.Read("domains/search.json", 200, """{"recsindb":"3"}""");

        Assert.False(reply.IsError);
        Assert.Null(reply.ErrorText);
        Assert.Equal("3", reply.Root.Text("recsindb"));
    }

    /// <summary>An error status, in any case, is a failure, and the sentence is read from the message member.</summary>
    [Fact]
    public void Read_ErrorStatusWithAMessage_IsAFailureWithItsSentence()
    {
        var reply = ResellerClubReplyReader.Read(
            "domains/search.json",
            500,
            """{"status":"ERROR","message":"A sentence."}""");

        Assert.True(reply.IsError);
        Assert.Equal("A sentence.", reply.ErrorText);
    }

    /// <summary>When there is no message member the sentence is read from the error member.</summary>
    [Fact]
    public void Read_ErrorStatusWithAnErrorMember_ReadsItsSentence()
    {
        var reply = ResellerClubReplyReader.Read(
            "domains/search.json",
            500,
            """{"status":"error","error":"Another sentence."}""");

        Assert.True(reply.IsError);
        Assert.Equal("Another sentence.", reply.ErrorText);
    }

    /// <summary>A sentence in an answer that does not report a failure is not kept, because nothing failed.</summary>
    [Fact]
    public void Read_MessageWithoutAnErrorStatus_KeepsNoSentence()
    {
        var reply = ResellerClubReplyReader.Read("domains/search.json", 200, """{"status":"Success","message":"Done"}""");

        Assert.False(reply.IsError);
        Assert.Null(reply.ErrorText);
    }

    /// <summary>A body that is not JSON throws a fault that names the path and the status and nothing of the body.</summary>
    [Fact]
    public void Read_BodyThatIsNotJson_ThrowsNotJson()
    {
        var failure = Assert.Throws<ResellerClubApiException>(
            () => ResellerClubReplyReader.Read("domains/search.json", 200, "<html>secret</html>"));

        Assert.Equal(ResellerClubApiFault.NotJson, failure.Fault);
        Assert.Equal("domains/search.json", failure.Path);
        Assert.Equal(200, failure.HttpStatus);
        Assert.DoesNotContain("secret", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>The reader that tolerates a body that is not JSON answers nothing for it.</summary>
    [Fact]
    public void TryRead_BodyThatIsNotJson_IsNull()
    {
        Assert.Null(ResellerClubReplyReader.TryRead("Internal Server Error"));
        Assert.Null(ResellerClubReplyReader.TryRead(string.Empty));
    }

    /// <summary>A body that is JSON but not an object reads as an answer with no members.</summary>
    [Fact]
    public void TryRead_JsonThatIsNotAnObject_IsAnAnswerWithNoMembers()
    {
        var reply = ResellerClubReplyReader.TryRead("123");

        Assert.NotNull(reply);
        Assert.False(reply.IsError);
        Assert.Equal("123", reply.Root.Scalar());
    }
}
