using Scraper.Application.Ai;
using static Scraper.Application.Tests.AskTestData;

namespace Scraper.Application.Tests;

/// <summary>The server's citation check (P18a): citations come only from the excerpts sent; unsent numbers are removed.</summary>
public class CitationCheckTests
{
    private static readonly IReadOnlyList<Scraper.Application.Search.RetrievedChunk> Sent =
        [Chunk("a"), Chunk("b", site: "jenkins-community", licence: "No licence stated: short quotes only"), Chunk("c")];

    [Fact]
    public void Every_sentence_cited_is_grounded_with_citations_from_the_database()
    {
        var result = CitationCheck.Evaluate("Use `withCredentials` [1]. A forum post says `it works` [2][1].", false, Sent, "claude-haiku-5-5");

        Assert.Equal(AskStatus.Grounded, result.Status);
        Assert.Equal("Use `withCredentials` [1]. A forum post says `it works` [2][1].", result.Text);
        Assert.Equal([1, 2], result.Citations.Select(c => c.Number));
        var forum = result.Citations[1];
        Assert.Equal((Id("b"), "jenkins-community", "https://jenkins-community.example/b", "Title b", "No licence stated: short quotes only"),
            (forum.ChunkId, forum.SiteId, forum.Url, forum.Title, forum.Licence));
        Assert.Equal("Snippet of <mark>b</mark> &lt;b&gt;", forum.Snippet); // safe HTML
        Assert.Equal("claude-haiku-5-5", result.Model);
    }

    [Fact]
    public void A_number_that_was_not_sent_is_removed_and_the_answer_is_unverified()
    {
        var result = CitationCheck.Evaluate("Pipelines run on agents [1][9]. Stages run in order [7].", false, Sent, null);

        Assert.Equal(AskStatus.Unverified, result.Status);
        Assert.Equal("Pipelines run on agents [1]. Stages run in order.", result.Text);
        Assert.Equal([1], result.Citations.Select(c => c.Number));
        Assert.Equal("[7][9] weren't among the 3 excerpts sent and were removed; 1 sentence cites no excerpt.", result.Reason);
    }

    [Fact]
    public void Numbers_in_one_bracket_are_filtered_one_by_one()
    {
        var result = CitationCheck.Evaluate("Both say so [1, 12, 3].", false, Sent, null);

        Assert.Equal("Both say so [1, 3].", result.Text);
        Assert.Equal([1, 3], result.Citations.Select(c => c.Number));
        Assert.Equal(AskStatus.Unverified, result.Status);
    }

    [Fact]
    public void A_sentence_without_a_citation_makes_it_unverified()
    {
        var result = CitationCheck.Evaluate("Use `withCredentials` [1]. It is also the safest way.", false, Sent, null);

        Assert.Equal(AskStatus.Unverified, result.Status);
        Assert.Equal("1 sentence cites no excerpt.", result.Reason);
    }

    [Fact]
    public void An_answer_without_citations_is_unverified()
    {
        var result = CitationCheck.Evaluate("Jenkins is a CI server.", false, Sent, null);

        Assert.Equal(AskStatus.Unverified, result.Status);
        Assert.Empty(result.Citations);
        Assert.Equal("The answer cites no excerpt.", result.Reason);
    }

    [Fact]
    public void Not_in_sources_is_refused_and_its_citations_are_dropped()
    {
        var result = CitationCheck.Evaluate("The sources don't cover it [2].", true, Sent, "claude-haiku-5-5");

        Assert.Equal(AskStatus.Refused, result.Status);
        Assert.Empty(result.Citations);
        Assert.Equal("The sources don't cover it [2].", result.Text);
    }

    [Fact]
    public void A_year_in_brackets_is_not_a_citation_and_a_citation_after_the_full_stop_counts()
    {
        var result = CitationCheck.Evaluate("Released in [2024] with pipelines [1]. Agents connect over SSH. [3]", false, Sent, null);

        Assert.Equal(AskStatus.Grounded, result.Status);
        Assert.Equal([1, 3], result.Citations.Select(c => c.Number));
    }

    [Fact]
    public void Code_blocks_and_list_lead_ins_need_no_citation()
    {
        var answer = "Add this stage:\n```groovy\nstage('Build') {\n  sh 'mvn -B verify'\n}\n```\n- It runs Maven [1].\n- It fails on test errors [3].";

        var result = CitationCheck.Evaluate(answer, false, Sent, null);

        Assert.Equal(AskStatus.Grounded, result.Status);
    }

    [Fact]
    public void A_full_stop_inside_inline_code_ends_no_sentence()
    {
        var result = CitationCheck.Evaluate("Credentials are bound inside the block `{ ... }` of the step [1]. Use `sh 'make. all'` too [3].", false, Sent, null);

        Assert.Equal(AskStatus.Grounded, result.Status);
    }

    [Fact]
    public void A_url_the_model_wrote_never_becomes_a_citation_url()
    {
        var result = CitationCheck.Evaluate("See https://evil.example/phish for details [1].", false, Sent, null);

        Assert.Equal("https://jenkins-io.example/a", Assert.Single(result.Citations).Url);
    }
}
