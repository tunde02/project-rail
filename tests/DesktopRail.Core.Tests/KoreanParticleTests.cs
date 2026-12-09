using DesktopRail.Core.Story;

namespace DesktopRail.Core.Tests;

/// <summary>한글 조사 자동 처리(COMPANION_V2_TECH 5.3절, #25 약어 규칙).</summary>
public class KoreanParticleTests
{
    [Theory]
    // 한글 받침 / 무받침 / ㄹ받침
    [InlineData("보고서", "{task|을/를}", "보고서를")]
    [InlineData("기획안", "{task|을/를}", "기획안을")]
    [InlineData("메일", "{task|으로/로}", "메일로")]
    [InlineData("회의록", "{task|으로/로}", "회의록으로")]
    [InlineData("정리", "{task|으로/로}", "정리로")]
    [InlineData("빨래", "{task|은/는}", "빨래는")]
    [InlineData("청소", "{task|이/가}", "청소가")]
    [InlineData("숙제", "{task|과/와}", "숙제와")]
    [InlineData("책상", "{task|과/와}", "책상과")]
    [InlineData("민준", "{task|아/야}", "민준아")]
    [InlineData("지수", "{task|아/야}", "지수야")]
    [InlineData("발표", "{task|이/}에요", "발표에요")]
    [InlineData("마감", "{task|이/}에요", "마감이에요")]
    // 숫자
    [InlineData("과제 1", "{task|을/를}", "과제 1을")]
    [InlineData("과제 2", "{task|을/를}", "과제 2를")]
    [InlineData("3", "{task|이/가}", "3이")]
    [InlineData("7", "{task|으로/로}", "7로")]
    [InlineData("6", "{task|으로/로}", "6으로")]
    [InlineData("9", "{task|은/는}", "9는")]
    // 대문자 약어: L·M·N·R만 받침(L·R은 ㄹ)
    [InlineData("PPT", "{task|을/를}", "PPT를")]
    [InlineData("API", "{task|을/를}", "API를")]
    [InlineData("PR", "{task|으로/로}", "PR로")]
    [InlineData("SQL", "{task|으로/로}", "SQL로")]
    [InlineData("HTML", "{task|으로/로}", "HTML로")]
    [InlineData("LLM", "{task|을/를}", "LLM을")]
    [InlineData("발표 PPT", "{task|이/가}", "발표 PPT가")]
    [InlineData("iOS", "{task|을/를}", "iOS를")]
    // 소문자·혼합 단어
    [InlineData("docker", "{task|을/를}", "docker를")]
    [InlineData("node", "{task|은/는}", "node는")]
    [InlineData("excel", "{task|으로/로}", "excel로")]
    [InlineData("git", "{task|을/를}", "git을")]
    // 뒤쪽 괄호·따옴표·문장부호 건너뜀
    [InlineData("보고서(초안)", "{task|을/를}", "보고서(초안)을")]
    [InlineData("「메일」", "{task|을/를}", "「메일」을")]
    [InlineData("장보기!", "{task|은/는}", "장보기!는")]
    public void Render_ChoosesParticleByEnding(string task, string template, string expected) =>
        Assert.Equal(expected, KoreanParticle.Render(template, task));

    [Fact]
    public void Render_PlainTokenAndMultipleTokens()
    {
        Assert.Equal("오늘은 보고서 차례예요. 보고서를 끝내요.",
            KoreanParticle.Render("오늘은 {task} 차례예요. {task|을/를} 끝내요.", "보고서"));
    }

    [Theory]
    [InlineData("★", "{task|을/를}", "★을(를)")]
    [InlineData("漢字", "{task|으로/로}", "漢字(으)로")]
    [InlineData("…", "{task|이/}다", "…(이)다")]
    public void Render_UnknownEndingWritesBothForms(string task, string template, string expected) =>
        Assert.Equal(expected, KoreanParticle.Render(template, task));

    [Theory]
    [InlineData("{task}", true)]
    [InlineData("{task|을/를} 해요", true)]
    [InlineData("{task|이/}라도", true)]
    [InlineData("{task|를/을}", false)]
    [InlineData("{task|의}", false)]
    [InlineData("{tasks}", false)]
    [InlineData("{task", false)]
    [InlineData("토큰 없음", true)]
    public void ValidateTokens_AllowsOnlyListedPairs(string text, bool ok)
    {
        Assert.Equal(ok, KoreanParticle.ValidateTokens(text, out var bad));
        if (!ok) Assert.NotNull(bad);
    }

    [Theory]
    [InlineData("가", KoreanEnding.NoFinal)]
    [InlineData("각", KoreanEnding.Final)]
    [InlineData("갈", KoreanEnding.Rieul)]
    [InlineData("ㅋㅋ", KoreanEnding.Final)]
    [InlineData("  ", KoreanEnding.Unknown)]
    [InlineData("", KoreanEnding.Unknown)]
    public void InspectEnding_Basics(string text, KoreanEnding expected) =>
        Assert.Equal(expected, KoreanParticle.InspectEnding(text));
}
