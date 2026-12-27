using Microsoft.Data.Sqlite;
using System.Globalization;
namespace CloseFlow;

public record LedgerLine(string Journal, string Account, long DebitCents, long CreditCents);
public record AuditEvent(int Sequence,string At,string Action,string Detail);
public record Report(long RevenueCents,long ExpenseCents,long NetIncomeCents,long TotalDebitsCents,long TotalCreditsCents,int JournalCount);
public record Notification(string Key,string Recipient,string Subject,string Status);
public record Snapshot(string Period,string Status,int CompletedSteps,int Attempts,string? Error,IReadOnlyList<LedgerLine> Ledger,Report? Report,IReadOnlyList<AuditEvent> Audit,IReadOnlyList<Notification> Notifications);
public sealed class CloseStore
{
    private readonly string connectionString;
    private static readonly LedgerLine[] Ledger = [
        new("J001","Cash",1250000,0),new("J001","Revenue",0,1250000),
        new("J002","Receivables",850000,0),new("J002","Revenue",0,850000),
        new("J003","Operating expense",420000,0),new("J003","Cash",0,420000),
        new("J004","Operating expense",180000,0),new("J004","Payables",0,180000),
        new("J005","Operating expense",210000,0),new("J005","Cash",0,210000)
    ];
    public CloseStore(string path)
    {
        connectionString = new SqliteConnectionStringBuilder { DataSource=path, DefaultTimeout=10 }.ToString();
        using var c=Open();
        using var q=c.CreateCommand();
        q.CommandText="""
          PRAGMA journal_mode=WAL;
          CREATE TABLE IF NOT EXISTS runs(period TEXT PRIMARY KEY,status TEXT NOT NULL,step INTEGER NOT NULL,attempts INTEGER NOT NULL,inject INTEGER NOT NULL,error TEXT);
          CREATE TABLE IF NOT EXISTS audit(id INTEGER PRIMARY KEY AUTOINCREMENT,period TEXT NOT NULL,at TEXT NOT NULL,action TEXT NOT NULL,detail TEXT NOT NULL);
          CREATE TABLE IF NOT EXISTS reports(period TEXT PRIMARY KEY,revenue INTEGER NOT NULL,expense INTEGER NOT NULL,debits INTEGER NOT NULL,credits INTEGER NOT NULL,journals INTEGER NOT NULL);
          CREATE TABLE IF NOT EXISTS outbox(key TEXT PRIMARY KEY,period TEXT NOT NULL,recipient TEXT NOT NULL,subject TEXT NOT NULL,status TEXT NOT NULL);
          """;
        q.ExecuteNonQuery();
    }
    public bool Valid(string p) => p.Length==7 && DateTime.TryParseExact(p,"yyyy-MM",CultureInfo.InvariantCulture,DateTimeStyles.None,out var d) && d.Year is >=2020 and <=2099;
    private SqliteConnection Open(){var c=new SqliteConnection(connectionString);c.Open();return c;}
    private static SqliteCommand Command(SqliteConnection c,SqliteTransaction? t,string sql,params (string,object?)[] args)
    {var q=c.CreateCommand();q.Transaction=t;q.CommandText=sql;foreach(var (k,v) in args)q.Parameters.AddWithValue(k,v??DBNull.Value);return q;}
    private static int Exec(SqliteConnection c,SqliteTransaction? t,string sql,params (string,object?)[] args){using var q=Command(c,t,sql,args);return q.ExecuteNonQuery();}
    private static void Audit(SqliteConnection c,SqliteTransaction t,string period,string action,string detail)=>Exec(c,t,"INSERT INTO audit(period,at,action,detail) VALUES($p,$at,$action,$detail)",("$p",period),("$at",DateTimeOffset.UtcNow.ToString("O")),("$action",action),("$detail",detail));
    public IReadOnlyList<string> List(){using var c=Open();using var q=Command(c,null,"SELECT period FROM runs ORDER BY period DESC");using var r=q.ExecuteReader();var result=new List<string>();while(r.Read())result.Add(r.GetString(0));return result;}
    public Snapshot Start(string p,bool fail)
    {
        using var c=Open();using var t=c.BeginTransaction(deferred:false);
        if(Exec(c,t,"INSERT OR IGNORE INTO runs VALUES($p,'Running',0,1,$f,NULL)",("$p",p),("$f",fail?1:0))==1)Audit(c,t,p,"Started","Synthetic ledger snapshot selected; close is ready to advance.");
        t.Commit();return Get(p);
    }
    public Snapshot Advance(string p)
    {
        using var c=Open();using var t=c.BeginTransaction(deferred:false);
        string status;int step;bool fail;
        using(var q=Command(c,t,"SELECT status,step,inject FROM runs WHERE period=$p",("$p",p)))
        using(var r=q.ExecuteReader()){if(!r.Read()){t.Commit();return Get(p);}status=r.GetString(0);step=r.GetInt32(1);fail=r.GetInt32(2)==1;}
        if(status!="Running"){t.Commit();return Get(p);}
        var structurallyValid=Ledger.Length>0&&Ledger.All(l=>!string.IsNullOrWhiteSpace(l.Journal)&&!string.IsNullOrWhiteSpace(l.Account)&&l.DebitCents>=0&&l.CreditCents>=0&&((l.DebitCents>0)!=(l.CreditCents>0)));
        var balanced=Ledger.GroupBy(l=>l.Journal).All(j=>j.Sum(x=>x.DebitCents)==j.Sum(x=>x.CreditCents));
        if((step==0&&!structurallyValid)||(step==1&&(!balanced||fail)))
        {
            var message=step==0?"Invalid ledger structure.":fail?"Simulated reconciliation service fault. Retry resumes here.":"An unbalanced journal requires correction.";
            Exec(c,t,"UPDATE runs SET status='Failed',error=$e,inject=0 WHERE period=$p",("$p",p),("$e",message));
            Audit(c,t,p,"Failed",message);t.Commit();return Get(p);
        }
        var detail=step switch {0=>$"Validated {Ledger.Length} synthetic ledger lines and {Ledger.Select(l=>l.Journal).Distinct().Count()} journals.",1=>"Every journal balances; debits equal credits.",2=>"Persisted financial summary using exact integer cents.",3=>"Queued simulated stakeholder event; no external message was sent.",_=>"No work"};
        if(step==2)
        {
            var revenue=Ledger.Where(x=>x.Account=="Revenue").Sum(x=>x.CreditCents-x.DebitCents);
            var expense=Ledger.Where(x=>x.Account=="Operating expense").Sum(x=>x.DebitCents-x.CreditCents);
            Exec(c,t,"INSERT OR IGNORE INTO reports VALUES($p,$r,$e,$d,$c,$n)",("$p",p),("$r",revenue),("$e",expense),("$d",Ledger.Sum(x=>x.DebitCents)),("$c",Ledger.Sum(x=>x.CreditCents)),("$n",Ledger.Select(x=>x.Journal).Distinct().Count()));
        }
        if(step==3)
            Exec(c,t,"INSERT OR IGNORE INTO outbox VALUES($k,$p,'Finance stakeholders (demo)',$s,'Simulated')",("$k",p+":close-completed"),("$p",p),("$s","Close completed: "+p));
        var action=new[]{"Validated","Reconciled","Report generated","Completed"}[step];
        Exec(c,t,"UPDATE runs SET step=step+1,status=$s,error=NULL WHERE period=$p",("$p",p),("$s",step==3?"Completed":"Running"));
        Audit(c,t,p,action,detail);t.Commit();return Get(p);
    }
    public Snapshot Retry(string p)
    {
        using var c=Open();using var t=c.BeginTransaction(deferred:false);
        if(Exec(c,t,"UPDATE runs SET status='Running',attempts=attempts+1,error=NULL WHERE period=$p AND status='Failed'",("$p",p))==1)Audit(c,t,p,"Retried","Resumed from last committed checkpoint; completed steps are preserved.");
        t.Commit();return Get(p);
    }
    public Snapshot Get(string p)
    {
        using var c=Open();using var t=c.BeginTransaction(deferred:true);string status="NotStarted";int step=0,attempts=0;string? error=null;
        using(var q=Command(c,t,"SELECT status,step,attempts,error FROM runs WHERE period=$p",("$p",p)))
        using(var r=q.ExecuteReader())if(r.Read()){status=r.GetString(0);step=r.GetInt32(1);attempts=r.GetInt32(2);error=r.IsDBNull(3)?null:r.GetString(3);}
        Report? report=null;
        using(var q=Command(c,t,"SELECT revenue,expense,debits,credits,journals FROM reports WHERE period=$p",("$p",p)))
        using(var r=q.ExecuteReader())if(r.Read())report=new(r.GetInt64(0),r.GetInt64(1),r.GetInt64(0)-r.GetInt64(1),r.GetInt64(2),r.GetInt64(3),r.GetInt32(4));
        var audit=new List<AuditEvent>();
        using(var q=Command(c,t,"SELECT id,at,action,detail FROM audit WHERE period=$p ORDER BY id",("$p",p)))
        using(var r=q.ExecuteReader())while(r.Read())audit.Add(new(r.GetInt32(0),r.GetString(1),r.GetString(2),r.GetString(3)));
        var notifications=new List<Notification>();
        using(var q=Command(c,t,"SELECT key,recipient,subject,status FROM outbox WHERE period=$p",("$p",p)))
        using(var r=q.ExecuteReader())while(r.Read())notifications.Add(new(r.GetString(0),r.GetString(1),r.GetString(2),r.GetString(3)));
        t.Commit();return new(p,status,step,attempts,error,Ledger,report,audit,notifications);
    }
}
