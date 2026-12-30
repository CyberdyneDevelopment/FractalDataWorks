using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Fdw.Operations.Abstractions.Policies;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of EvaluationSubjectFacts.feature (FDW-9499): each option of EvaluationSubjects against its record. A record is made without its constructor, so no
/// value is chosen for it: the names of its facts and the option it says it is do not depend on its values.
/// </summary>
[Binding]
internal sealed class EvaluationSubjectFactSteps
{
    private static IEvaluationSubject Record(IEvaluationSubjectType subject) =>
        Assert.IsAssignableFrom<IEvaluationSubject>(RuntimeHelpers.GetUninitializedObject(subject.RecordType));

    [Then("every subject's record reports the facts its option declares")]
    public static void EveryRecordReportsItsFacts()
    {
        var subjects = EvaluationSubjects.All();
        Assert.NotEmpty(subjects);
        Assert.All(subjects, subject =>
            Assert.Equal(subject.Facts.Select(fact => fact.Name).Order(StringComparer.Ordinal), Record(subject).Facts.Keys.Order(StringComparer.Ordinal)));
    }

    [Then("every subject's record says it is that subject")]
    public static void EveryRecordIsItsSubject() =>
        Assert.All(EvaluationSubjects.All(), subject => Assert.Equal(subject.Name, Record(subject).SubjectType.Name));

    [Then("the subject {string} is reported as a {string} with the facts {string}")]
    public static void TheSubjectsFacts(string subject, string record, string facts)
    {
        var option = EvaluationSubjects.ByName(subject);
        Assert.False(ReferenceEquals(option, EvaluationSubjects.NotFound), subject);
        Assert.Equal(record, option.RecordType.Name);
        Assert.Equal(facts.Split(", "), option.Facts.Select(fact => fact.Name));
    }
}
