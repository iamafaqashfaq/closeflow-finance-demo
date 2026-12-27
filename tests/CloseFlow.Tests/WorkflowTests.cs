using CloseFlow;
using Xunit;
public class WorkflowTests : IDisposable
{
    private readonly string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".db");
    private CloseStore Db => new(path);
    public void Dispose(){Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();foreach(var suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    [Fact] public void StartsOnce(){var d=Db;d.Start("2026-11",false);var s=d.Start("2026-11",true);Assert.Single(s.Audit);Assert.Equal(1,s.Attempts);}
    [Fact] public void ExactReportAndOutbox(){var d=Db;d.Start("2026-11",false);for(int i=0;i<4;i++)d.Advance("2026-11");var s=d.Get("2026-11");Assert.Equal("Completed",s.Status);Assert.Equal(2100000,s.Report!.RevenueCents);Assert.Equal(810000,s.Report.ExpenseCents);Assert.Equal(1290000,s.Report.NetIncomeCents);Assert.Equal(s.Report.TotalDebitsCents,s.Report.TotalCreditsCents);Assert.Single(s.Notifications);Assert.Equal("Simulated",s.Notifications[0].Status);Assert.Equal(5,s.Audit.Count);}
    [Fact] public void FailureRetryResumesCheckpoint(){var d=Db;d.Start("2026-11",true);d.Advance("2026-11");var s=d.Advance("2026-11");Assert.Equal("Failed",s.Status);Assert.Equal(1,s.CompletedSteps);Assert.Null(s.Report);Assert.Empty(s.Notifications);Assert.Equal(s.Audit.Count,d.Advance("2026-11").Audit.Count);var t=d.Retry("2026-11");Assert.Equal(2,t.Attempts);for(int i=0;i<3;i++)d.Advance("2026-11");Assert.Equal("Completed",d.Get("2026-11").Status);Assert.Single(d.Get("2026-11").Audit,a=>a.Action=="Validated");}
    [Fact] public void CompletedAdvanceAndRetryDoNothing(){var d=Db;d.Start("2026-11",false);for(int i=0;i<4;i++)d.Advance("2026-11");var s=d.Advance("2026-11");d.Retry("2026-11");d.Start("2026-11",true);Assert.Equal(5,d.Get("2026-11").Audit.Count);Assert.Single(s.Notifications);}
    [Fact] public void RestartPersists(){var d=Db;d.Start("2026-11",false);d.Advance("2026-11");var reopened=Db;Assert.Equal(1,reopened.Get("2026-11").CompletedSteps);Assert.Equal(2,reopened.Get("2026-11").Audit.Count);}
    [Fact] public async Task ParallelAdvancesAreSerialized(){var d=Db;d.Start("2026-11",false);await Task.WhenAll(Enumerable.Range(0,12).Select(_=>Task.Run(()=>d.Advance("2026-11"))));var s=d.Get("2026-11");Assert.Equal("Completed",s.Status);Assert.Single(s.Notifications);Assert.Equal(5,s.Audit.Count);}
    [Theory][InlineData("2026-13")][InlineData("2026-1")][InlineData("2019-12")][InlineData("abc")] public void RejectsInvalidPeriods(string p)=>Assert.False(Db.Valid(p));
    [Fact] public void PeriodsIndependent(){var d=Db;d.Start("2026-11",false);d.Start("2026-10",true);d.Advance("2026-11");Assert.Equal(0,d.Get("2026-10").CompletedSteps);Assert.Equal(2,d.List().Count);}
    [Fact] public void UnstartedIsReadOnly(){var d=Db;Assert.Equal("NotStarted",d.Advance("2026-11").Status);Assert.Empty(d.List());}
}
