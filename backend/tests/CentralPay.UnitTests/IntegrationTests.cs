using CentralPay.Application.Integrations;
using CentralPay.Domain.Common;
using CentralPay.Domain.Entities;

namespace CentralPay.UnitTests;

/// <summary>CT-22 (domínio): regras de remetente e ciclo de vida da integração.</summary>
public class IntegrationRuleTests
{
    private static IntegrationRule Rule(string sender, string? subject = null) => new(Guid.NewGuid(), Guid.NewGuid(), sender, subject, Guid.NewGuid());

    [Theory]
    [InlineData("Faturas@Agua-Ficticia.example", "faturas@agua-ficticia.example", false)]
    [InlineData("agua-ficticia.example", "@agua-ficticia.example", true)]
    [InlineData("@agua-ficticia.example", "@agua-ficticia.example", true)]
    public void Normalizes_sender(string input, string stored, bool isDomain)
    {
        var rule = Rule(input);
        Assert.Equal((stored, isDomain), (rule.SenderPattern, rule.IsDomain));
    }

    [Theory]
    [InlineData("")]
    [InlineData("from:(*)")]
    [InlineData("a@b.example OR c@d.example")]
    [InlineData("a b@c.example")]
    [InlineData("\"x\"@c.example")]
    [InlineData("a@b")]
    [InlineData("{a}@b.example")]
    public void Rejects_senders_that_could_change_the_search(string input) =>
        Assert.Equal("REMETENTE_INVALIDO", Assert.Throws<DomainException>(() => Rule(input)).Code);

    [Theory]
    [InlineData("OR from:x")]
    [InlineData("fatura (dezembro)")]
    public void Rejects_subject_terms_with_operators(string subject) =>
        Assert.Equal("ASSUNTO_INVALIDO", Assert.Throws<DomainException>(() => Rule("a@b.example", subject)).Code);

    [Theory]
    [InlineData("faturas@agua-ficticia.example", null, "faturas@agua-ficticia.example", "Qualquer", true)]
    [InlineData("faturas@agua-ficticia.example", null, "outro@agua-ficticia.example", "Qualquer", false)]
    [InlineData("@agua-ficticia.example", null, "qualquer@agua-ficticia.example", "x", true)]
    [InlineData("@agua-ficticia.example", null, "x@sub.agua-ficticia.example", "x", false)]
    [InlineData("@agua-ficticia.example", null, "x@agua-ficticia.example.golpe.example", "x", false)]
    [InlineData("@agua-ficticia.example", null, "x@outra-agua-ficticia.example", "x", false)]
    [InlineData("@agua-ficticia.example", "fatura dezembro", "x@agua-ficticia.example", "Sua FATURA de Dezembro", true)]
    [InlineData("@agua-ficticia.example", "fatura dezembro", "x@agua-ficticia.example", "Sua fatura de novembro", false)]
    [InlineData("@agua-ficticia.example", null, null, "x", false)]
    public void Matches_exact_sender_or_domain_and_all_terms(string sender, string? terms, string? from, string subject, bool expected) =>
        Assert.Equal(expected, Rule(sender, terms).Matches(from, subject));

    [Fact]
    public void Inactive_rule_never_matches()
    {
        var rule = Rule("a@b.example");
        rule.Update(null, null, null, false);
        Assert.False(rule.Matches("a@b.example", "x"));
    }

    [Fact]
    public void Query_lists_only_rule_senders_and_the_date_window()
    {
        var query = EmailSync.BuildQuery([Rule("a@b.example"), Rule("c.example"), Rule("A@B.example")], new DateTimeOffset(2026, 9, 21, 23, 0, 0, TimeSpan.FromHours(-3)));
        Assert.Equal("from:(a@b.example OR @c.example) has:attachment after:2026/09/22", query);
    }
}

public class IntegrationLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Activation_disconnection_and_reconnection()
    {
        var i = new Integration(Guid.NewGuid(), IntegrationType.GMAIL);
        i.BeginAuthorization("hash", "verificador", Now.AddMinutes(10));
        Assert.Equal(IntegrationStatus.PENDENTE, i.Status);
        Assert.Equal("TOKEN_AUSENTE", Assert.Throws<DomainException>(() => i.Activate("", null, null, Now)).Code);

        i.ClearPendingAuthorization();
        i.Activate("r-1", "openid email", "ti•••@gmail.com", Now);
        Assert.Equal((IntegrationStatus.ATIVA, "r-1"), (i.Status, i.RefreshToken));
        Assert.Null(i.PendingVerifier);

        i.Configure(true, 30);
        i.RecordSyncSuccess(Now, Now.AddMinutes(1));
        Assert.Equal(Now, i.SyncedThrough);

        i.RequireReconnection("AUTORIZACAO_REVOGADA");
        Assert.Equal((IntegrationStatus.REQUER_RECONEXAO, null, "AUTORIZACAO_REVOGADA"), (i.Status, i.RefreshToken, i.LastErrorCode));

        i.Activate("r-2", null, "ti•••@gmail.com", Now);
        Assert.Null(i.LastErrorCode);
        i.Disconnect(Now);
        Assert.Equal((IntegrationStatus.DESCONECTADA, null, false, (DateTimeOffset?)null), (i.Status, i.RefreshToken, i.SyncEnabled, i.SyncedThrough));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public void Initial_period_is_bounded(int days) =>
        Assert.Equal("PERIODO_INVALIDO", Assert.Throws<DomainException>(() => new Integration(Guid.NewGuid(), IntegrationType.GMAIL).Configure(null, days)).Code);

    [Theory]
    [InlineData("fulano.de.tal@gmail.com", "fu•••@gmail.com")]
    [InlineData("a@gmail.com", "a•••@gmail.com")]
    [InlineData(null, null)]
    public void Masks_account(string? email, string? masked) => Assert.Equal(masked, Integration.MaskAddress(email));

    [Fact]
    public void Subject_terms_ignore_case_and_accents_and_report_what_failed()
    {
        var rule = new IntegrationRule(Guid.NewGuid(), Guid.NewGuid(), "financeiro@imobiliaria-ficticia.example", "Aluguél vencto", Guid.NewGuid());
        Assert.Equal(RuleMatch.Ok, rule.Check("financeiro@imobiliaria-ficticia.example", "IMOBILIARIA - ALUGUEL VENCTO 08/12/2026"));
        Assert.Equal(RuleMatch.Subject, rule.Check("financeiro@imobiliaria-ficticia.example", "IMOBILIARIA - CONDOMINIO"));
        Assert.Equal(RuleMatch.Sender, rule.Check("central@imobiliaria-ficticia.example", "ALUGUEL VENCTO"));
    }
}
