using System.Text.Json;
using Innovayse.Hostpanel.Plugins.ResellerClub.Infrastructure.Json;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Tests.Infrastructure.Json;

/// <summary>The loose view of an answer: a number can be text, a flag a word, and a wrong shape reads as nothing.</summary>
public sealed class ResellerClubJsonObjectTests
{
    /// <summary>Reads a JSON text into the view.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The view of its root.</returns>
    private static ResellerClubJsonObject View(string json)
    {
        using var document = JsonDocument.Parse(json);
        return new ResellerClubJsonObject(document.RootElement.Clone());
    }

    /// <summary>A member reads as text whether the answer wrote it as a string, a number or a flag.</summary>
    [Fact]
    public void Text_ScalarMembers_ReadAsText()
    {
        var view = View("""{"a":"x","b":42,"c":true,"d":false}""");

        Assert.Equal("x", view.Text("a"));
        Assert.Equal("42", view.Text("b"));
        Assert.Equal("true", view.Text("c"));
        Assert.Equal("false", view.Text("d"));
    }

    /// <summary>A missing member, a null, an object and an array read as nothing, and so does a value that is no object.</summary>
    [Fact]
    public void Text_MissingNullOrStructuredMember_ReadsAsNull()
    {
        var view = View("""{"n":null,"o":{"x":1},"l":[1]}""");

        Assert.Null(view.Text("missing"));
        Assert.Null(view.Text("n"));
        Assert.Null(view.Text("o"));
        Assert.Null(view.Text("l"));
        Assert.Null(View("[1]").Text("a"));
    }

    /// <summary>A whole number is read from a number or from text, and nothing else is a number.</summary>
    [Fact]
    public void Number_WholeNumberAsNumberOrText_IsRead()
    {
        var view = View("""{"a":7,"b":"8","c":"-1","d":"1.5","e":"x"}""");

        Assert.Equal(7L, view.Number("a"));
        Assert.Equal(8L, view.Number("b"));
        Assert.Null(view.Number("c"));
        Assert.Null(view.Number("d"));
        Assert.Null(view.Number("e"));
        Assert.Null(view.Number("missing"));
    }

    /// <summary>A flag is the word true or false in any case, and anything else is not a flag.</summary>
    [Fact]
    public void Flag_WordsInAnyCase_AreFlags()
    {
        var view = View("""{"a":"TRUE","b":"False","c":true,"d":"yes","e":1}""");

        Assert.True(view.Flag("a"));
        Assert.False(view.Flag("b"));
        Assert.True(view.Flag("c"));
        Assert.Null(view.Flag("d"));
        Assert.Null(view.Flag("e"));
        Assert.Null(view.Flag("missing"));
    }

    /// <summary>A member that is a value is read as a view of its own, and a missing one as nothing.</summary>
    [Fact]
    public void Child_ObjectMember_IsAViewOfItsOwn()
    {
        var view = View("""{"inner":{"a":"x"}}""");

        Assert.Equal("x", view.Child("inner")?.Text("a"));
        Assert.Null(view.Child("missing"));
        Assert.Null(View("[]").Child("inner"));
    }

    /// <summary>An array of scalars is read as text in order; a member that is no array reads as nothing.</summary>
    [Fact]
    public void Texts_ArrayOfScalars_ReadsInOrder()
    {
        var view = View("""{"a":["x",2,true,null,{"b":1}],"b":"x"}""");

        Assert.Equal(new[] { "x", "2", "true" }, view.Texts("a"));
        Assert.Null(view.Texts("b"));
        Assert.Null(view.Texts("missing"));
    }

    /// <summary>The members are listed with their names in the order the answer has them.</summary>
    [Fact]
    public void Members_Object_ListsNamesInOrder()
    {
        var view = View("""{"b":1,"a":2}""");

        Assert.Equal(new[] { "b", "a" }, view.Members().Select(member => member.Key));
        Assert.Empty(View("[1]").Members());
    }

    /// <summary>The rows of a search are the members that are objects.</summary>
    [Fact]
    public void Objects_SearchAnswer_ListsTheRowsOnly()
    {
        var view = View("""{"recsindb":"2","1":{"a":"x"},"2":{"a":"y"}}""");

        Assert.Equal(new[] { "x", "y" }, view.Objects().Select(row => row.Text("a")));
    }

    /// <summary>An answer that is a bare number or string reads as that text, and an object does not.</summary>
    [Fact]
    public void Scalar_BareValue_ReadsAsText()
    {
        Assert.Equal("123", View("123").Scalar());
        Assert.Equal("abc", View("\"abc\"").Scalar());
        Assert.Null(View("{}").Scalar());
        Assert.False(View("123").IsObject);
        Assert.True(View("{}").IsObject);
    }
}
