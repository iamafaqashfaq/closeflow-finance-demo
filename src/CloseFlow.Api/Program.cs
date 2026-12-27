using CloseFlow;
using Microsoft.AspNetCore.Http.Json;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);
builder.Services.Configure<JsonOptions>(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSingleton(new CloseStore(builder.Configuration["CloseFlow:Database"] ?? "closeflow.db"));
var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/api/periods", (CloseStore db) => db.List());
app.MapGet("/api/periods/{period}", (string period, CloseStore db) => db.Valid(period) ? Results.Ok(db.Get(period)) : Results.BadRequest(new { error = "Use YYYY-MM, 2020–2099." }));
app.MapPost("/api/periods/{period}/start", (string period, StartRequest input, CloseStore db) =>
    db.Valid(period) ? Results.Ok(db.Start(period, input.SimulateFailure)) : Results.BadRequest(new {error="Invalid period"}));
app.MapPost("/api/periods/{period}/advance", (string period, CloseStore db) =>
    db.Valid(period) ? Results.Ok(db.Advance(period)) : Results.BadRequest(new {error="Invalid period"}));
app.MapPost("/api/periods/{period}/retry", (string period, CloseStore db) =>
    db.Valid(period) ? Results.Ok(db.Retry(period)) : Results.BadRequest(new {error="Invalid period"}));
app.MapGet("/health", () => Results.Ok(new {status="ready"}));
app.Run();
record StartRequest(bool SimulateFailure);
