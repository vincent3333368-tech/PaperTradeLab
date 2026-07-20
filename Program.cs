using PaperTradeLab.Models;
using PaperTradeLab.Services;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<AppStore>();
builder.Services.AddSingleton<AuthService>();
builder.Services.AddSingleton<ISecurityMasterService, DemoSecurityMasterService>();
builder.Services.AddSingleton<IMarketDataProvider, DemoMarketDataProvider>();
builder.Services.AddSingleton<MarketClockService>();
builder.Services.AddSingleton<TradingService>();
builder.Services.AddSingleton<BacktestService>();
builder.Services.AddSingleton<RiskSandboxService>();
builder.Services.AddSingleton<InvestorGrowthService>();
builder.Services.AddSingleton<LearningCaseService>();
builder.Services.AddSingleton<AuditService>();
builder.Services.AddSingleton<AccountLifecycleService>();
builder.Services.AddHostedService<OrderMatchingWorker>();
builder.Services.AddHostedService<PriceAlertWorker>();
builder.Services.AddProblemDetails();
builder.Services.AddRateLimiter(options =>
{
    options.GlobalLimiter=PartitionedRateLimiter.Create<HttpContext,string>(ctx=>RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString()??"local", _=>new FixedWindowRateLimiterOptions { PermitLimit=240,Window=TimeSpan.FromMinutes(1),QueueLimit=0 }));
    options.RejectionStatusCode=429;
});

var app = builder.Build();
app.UseExceptionHandler();
app.Use(async (ctx,next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"]="nosniff";
    ctx.Response.Headers["X-Frame-Options"]="DENY";
    ctx.Response.Headers["Referrer-Policy"]="no-referrer";
    ctx.Response.Headers["Permissions-Policy"]="camera=(), microphone=(), geolocation=()";
    ctx.Response.Headers["Content-Security-Policy"]="default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; script-src 'self' 'unsafe-inline'; connect-src 'self'";
    await next();
});
app.UseRateLimiter();
app.UseDefaultFiles();
app.UseStaticFiles();

static IResult UnauthorizedResult() => Results.Json(new { error = "请先登录" }, statusCode: 401);
static object BuildDataCenter(ISecurityMasterService securityMaster)
{
    var health=securityMaster.GetHealth();
    var sources=new[]
    {
        new { Code="DEMO_SECURITY_MASTER",Name="Demo Security Master",Type="MASTER_DATA",Status="HEALTHY",Mode="DEMO",InstrumentCount=health.TotalInstruments,LastSuccessfulSync=health.LastSuccessfulSync,Capabilities=new[]{"symbols","exchanges","currencies","sectors","listing-status"},LicenseNote="Local educational catalog; replace with a licensed master-data provider before production." },
        new { Code="DEMO_QUOTE_ENGINE",Name="Demo Quote Engine",Type="MARKET_DATA",Status="HEALTHY",Mode="SIMULATED",InstrumentCount=health.TotalInstruments,LastSuccessfulSync=DateTimeOffset.UtcNow,Capabilities=new[]{"latest-quote","change-percent","multi-currency"},LicenseNote="Algorithm-generated quotes; not exchange market data." },
        new { Code="DEMO_HISTORY_ENGINE",Name="Demo History Engine",Type="HISTORICAL_DATA",Status="HEALTHY",Mode="SIMULATED",InstrumentCount=health.TotalInstruments,LastSuccessfulSync=DateTimeOffset.UtcNow,Capabilities=new[]{"daily-ohlcv","260-bars","backtest"},LicenseNote="Deterministic teaching candles; not suitable for investment decisions." },
        new { Code="DEMO_CORPORATE_ACTIONS",Name="Demo Corporate Actions",Type="CORPORATE_ACTIONS",Status="PARTIAL",Mode="DEMO",InstrumentCount=health.Markets.Where(x=>x.Key!="KR").Sum(x=>x.Value),LastSuccessfulSync=health.LastSuccessfulSync,Capabilities=new[]{"dividend","split","chart-marker"},LicenseNote="Sample events only; not actual company actions." }
    };
    return new
    {
        Health=health,
        Sources=sources,
        QualityRules=new[]
        {
            new { Code="UNIQUE_PRIMARY_ID",Name="Primary security ID is unique",Status=securityMaster.Instruments.Select(x=>x.Id).Distinct().Count()==health.TotalInstruments?"PASS":"FAIL",Detail=(string?)null },
            new { Code="MARKET_CURRENCY",Name="Market and currency are populated",Status=securityMaster.Instruments.All(x=>!string.IsNullOrWhiteSpace(x.Market)&&!string.IsNullOrWhiteSpace(x.Currency))?"PASS":"FAIL",Detail=(string?)null },
            new { Code="REFERENCE_PRICE",Name="Reference price is positive",Status=securityMaster.Instruments.All(x=>x.ReferencePrice>0)?"PASS":"FAIL",Detail=(string?)null },
            new { Code="GLOBAL_IDENTIFIER",Name="ISIN coverage",Status=health.MissingIsin==0?"PASS":"WARN",Detail=(string?)$"{health.MissingIsin} demo instruments do not have licensed ISIN data" }
        },
        Architecture=new { MasterData="ISecurityMasterService",MarketData="IMarketDataProvider",Contract="InstrumentId",ProductionRecommendation="Use licensed adapters and keep vendor credentials server-side" }
    };
}
static void SetSessionCookie(HttpResponse response, string token) => response.Cookies.Append("papertrade_session", token, new CookieOptions
{
    HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = false, MaxAge = TimeSpan.FromDays(7), IsEssential = true
});

app.MapPost("/api/auth/register", async (RegisterRequest request, AppStore store, AuthService auth, HttpContext ctx) =>
{
    var email = request.Email.Trim().ToLowerInvariant();
    if (email.Length < 5 || request.Password.Length < 8 || string.IsNullOrWhiteSpace(request.DisplayName)) return Results.BadRequest(new { error="邮箱、昵称或密码不符合要求；密码至少8位" });
    if (store.State.Users.Any(x => x.Email == email)) return Results.Conflict(new { error="邮箱已经注册" });
    var (hash, salt) = AuthService.HashPassword(request.Password);
    var user = new User { Email=email, DisplayName=request.DisplayName.Trim(), PasswordHash=hash, PasswordSalt=salt };
    await store.WriteAsync(s => { s.Users.Add(user); return user; });
    SetSessionCookie(ctx.Response, auth.CreateSession(user.Id));
    return Results.Ok(new { user.Id, user.Email, user.DisplayName, user.IsAdmin });
});

app.MapPost("/api/auth/login", (LoginRequest request, AppStore store, AuthService auth, HttpContext ctx) =>
{
    var user = store.State.Users.SingleOrDefault(x => x.Email == request.Email.Trim().ToLowerInvariant());
    if (user is null || !AuthService.Verify(request.Password, user)) return Results.Json(new { error="邮箱或密码错误" }, statusCode:401);
    SetSessionCookie(ctx.Response, auth.CreateSession(user.Id));
    return Results.Ok(new { user.Id, user.Email, user.DisplayName, user.IsAdmin });
});

app.MapPost("/api/auth/logout", (AuthService auth, HttpContext ctx) => { auth.Logout(ctx); ctx.Response.Cookies.Delete("papertrade_session"); return Results.NoContent(); });
app.MapGet("/api/auth/me", (AuthService auth, HttpContext ctx) => { var u=auth.CurrentUser(ctx); return u is null ? UnauthorizedResult() : Results.Ok(new { u.Id, u.Email, u.DisplayName, u.IsAdmin }); });

app.MapGet("/api/markets", (IMarketDataProvider market, MarketClockService clock) => Results.Ok(clock.Markets.Values.Select(m => new { Status=clock.GetStatus(m.Code), InstrumentCount=market.Instruments.Count(x=>x.Market==m.Code) })));
app.MapGet("/api/markets/{code}/status", (string code, DateTimeOffset? atUtc, MarketClockService clock) =>
{
    try { return Results.Ok(clock.GetStatus(code,atUtc)); }
    catch (KeyNotFoundException) { return Results.NotFound(new { error="市场不存在" }); }
});
app.MapGet("/api/instruments", (string? q, string? marketCode, IMarketDataProvider market) =>
{
    var items = market.Instruments.AsEnumerable();
    if (!string.IsNullOrWhiteSpace(q)) items = items.Where(x => x.Symbol.Contains(q, StringComparison.OrdinalIgnoreCase) || x.Name.Contains(q, StringComparison.OrdinalIgnoreCase));
    if (!string.IsNullOrWhiteSpace(marketCode)) items = items.Where(x => x.Market.Equals(marketCode, StringComparison.OrdinalIgnoreCase));
    return Results.Ok(items.Select(i => new { Instrument=i, Quote=market.GetQuote(i.Id) }));
});
app.MapGet("/api/discovery/instruments", (string? q, string? marketCode, string? sector, string? sort, int? page, int? pageSize, IMarketDataProvider market) =>
{
    var currentPage=Math.Max(1,page??1);
    var size=Math.Clamp(pageSize??18,6,60);
    var instruments=market.Instruments.AsEnumerable();
    if(!string.IsNullOrWhiteSpace(marketCode)) instruments=instruments.Where(x=>x.Market.Equals(marketCode,StringComparison.OrdinalIgnoreCase));
    if(!string.IsNullOrWhiteSpace(q)) instruments=instruments.Where(x=>x.Symbol.Contains(q,StringComparison.OrdinalIgnoreCase)||x.Name.Contains(q,StringComparison.OrdinalIgnoreCase)||x.Sector.Contains(q,StringComparison.OrdinalIgnoreCase));
    var availableSectors=instruments.Select(x=>x.Sector).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x).ToArray();
    if(!string.IsNullOrWhiteSpace(sector)) instruments=instruments.Where(x=>x.Sector.Equals(sector,StringComparison.OrdinalIgnoreCase));
    var quoted=instruments.Select(i=>new { Instrument=i,Quote=market.GetQuote(i.Id) });
    quoted=(sort?.ToUpperInvariant()) switch
    {
        "GAINERS"=>quoted.OrderByDescending(x=>x.Quote.ChangePercent).ThenBy(x=>x.Instrument.Symbol),
        "LOSERS"=>quoted.OrderBy(x=>x.Quote.ChangePercent).ThenBy(x=>x.Instrument.Symbol),
        "PRICE_DESC"=>quoted.OrderByDescending(x=>x.Quote.Price),
        "NAME"=>quoted.OrderBy(x=>x.Instrument.Name),
        _=>quoted.OrderBy(x=>x.Instrument.Market).ThenBy(x=>x.Instrument.Symbol)
    };
    var total=quoted.Count();
    var items=quoted.Skip((currentPage-1)*size).Take(size).ToArray();
    return Results.Ok(new { Items=items,Page=currentPage,PageSize=size,Total=total,HasMore=currentPage*size<total,Sectors=availableSectors });
});
app.MapGet("/api/discovery/overview", (string? marketCode, IMarketDataProvider market) =>
{
    var instruments=market.Instruments.AsEnumerable();
    if(!string.IsNullOrWhiteSpace(marketCode)) instruments=instruments.Where(x=>x.Market.Equals(marketCode,StringComparison.OrdinalIgnoreCase));
    var quoted=instruments.Select(i=>new { Instrument=i,Quote=market.GetQuote(i.Id) }).ToArray();
    var marketCounts=quoted.GroupBy(x=>x.Instrument.Market).OrderBy(x=>x.Key).Select(x=>new { Code=x.Key,Count=x.Count() });
    var sectorCounts=quoted.GroupBy(x=>x.Instrument.Sector).OrderByDescending(x=>x.Count()).ThenBy(x=>x.Key).Select(x=>new { Sector=x.Key,Count=x.Count() });
    var averageChange=quoted.Length==0?0:Math.Round(quoted.Average(x=>x.Quote.ChangePercent),2);
    return Results.Ok(new
    {
        Total=quoted.Length,
        AverageChange=averageChange,
        Advancers=quoted.Count(x=>x.Quote.ChangePercent>0),
        Decliners=quoted.Count(x=>x.Quote.ChangePercent<0),
        MarketCounts=marketCounts,
        SectorCounts=sectorCounts,
        TopGainers=quoted.OrderByDescending(x=>x.Quote.ChangePercent).Take(5),
        TopLosers=quoted.OrderBy(x=>x.Quote.ChangePercent).Take(5),
        DataMode="DEMO"
    });
});
app.MapGet("/api/instruments/{id}/quote", (string id, IMarketDataProvider market) => market.Find(id) is null ? Results.NotFound() : Results.Ok(market.GetQuote(id)));
app.MapGet("/api/instruments/{id}/candles", (string id, IMarketDataProvider market) => market.Find(id) is null ? Results.NotFound() : Results.Ok(market.GetCandles(id)));
app.MapGet("/api/instruments/{id}/chart", (string id, string? range, IMarketDataProvider market) =>
{
    var instrument=market.Find(id); if(instrument is null)return Results.NotFound();
    var days=(range?.ToUpperInvariant()) switch { "1M"=>22,"3M"=>66,"6M"=>132,"1Y"=>260,_=>66 };
    var candles=market.GetCandles(id,days); var quote=market.GetQuote(id); var actions=market.GetCorporateActions(id).Where(x=>x.ExDate>=candles[0].Time&&x.ExDate<=candles[^1].Time.AddDays(1));
    return Results.Ok(new { Instrument=instrument,Quote=quote,Range=range??"3M",Candles=candles,CorporateActions=actions,DataMode="DEMO",IsAdjusted=false });
});
app.MapGet("/api/instruments/{id}/corporate-actions", (string id, IMarketDataProvider market) => market.Find(id) is null ? Results.NotFound() : Results.Ok(market.GetCorporateActions(id)));
app.MapGet("/api/instruments/{id}/master", (string id, ISecurityMasterService securityMaster) => securityMaster.Find(id) is { } instrument ? Results.Ok(instrument) : Results.NotFound());
app.MapGet("/api/data/health", (ISecurityMasterService securityMaster) => Results.Ok(BuildDataCenter(securityMaster)));

app.MapGet("/api/accounts", (AuthService auth, AppStore store, HttpContext ctx) => { var u=auth.CurrentUser(ctx); return u is null ? UnauthorizedResult() : Results.Ok(store.State.Accounts.Where(x=>x.UserId==u.Id)); });
app.MapPost("/api/accounts", async (CreateAccountRequest request, AuthService auth, AppStore store, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx); if (user is null) return UnauthorizedResult();
    var currencies = new[] { "CNY", "USD", "JPY", "KRW" }; var markets = new[] { "US", "CN", "JP", "KR" };
    if (request.InitialCash < 1000 || request.InitialCash > 100_000_000) return Results.BadRequest(new { error="初始资金需在1,000至100,000,000之间" });
    if (!currencies.Contains(request.BaseCurrency) || request.AllowedMarkets.Length==0 || request.AllowedMarkets.Except(markets).Any()) return Results.BadRequest(new { error="币种或市场无效" });
    if (request.MaxPositionPercent is < 1 or > 100) return Results.BadRequest(new { error="单一持仓上限需在1%至100%之间" });
    var account = new SimulationAccount { UserId=user.Id, Name=request.Name.Trim(), InitialCash=request.InitialCash, Cash=request.InitialCash, BaseCurrency=request.BaseCurrency, AllowedMarkets=request.AllowedMarkets.Distinct().ToArray(), StrategyName=request.StrategyName.Trim(), HoldingHorizon=request.HoldingHorizon.Trim(), MaxPositionPercent=request.MaxPositionPercent };
    await store.WriteAsync(s => { s.Accounts.Add(account); s.Ledger.Add(new LedgerEntry { AccountId=account.Id, Type="INITIAL_DEPOSIT", Amount=account.InitialCash, Currency=account.BaseCurrency }); s.PortfolioSnapshots.Add(new PortfolioSnapshot { AccountId=account.Id,Cash=account.InitialCash,MarketValue=0,TotalEquity=account.InitialCash }); return account; });
    return Results.Created($"/api/accounts/{account.Id}", account);
});
app.MapDelete("/api/accounts/{id:guid}", async (Guid id, AuthService auth, AccountLifecycleService accounts, HttpContext ctx) =>
{
    var user = auth.CurrentUser(ctx);
    if (user is null) return UnauthorizedResult();
    if (!await accounts.DeleteAsync(user.Id, id)) return Results.NotFound(new { error = "模拟账户不存在" });
    return Results.NoContent();
});
app.MapGet("/api/accounts/{id:guid}/portfolio", (Guid id, AuthService auth, TradingService trading, HttpContext ctx) => { var u=auth.CurrentUser(ctx); if (u is null) return UnauthorizedResult(); try { return Results.Ok(trading.GetPortfolio(u.Id,id)); } catch { return Results.NotFound(); } });
app.MapGet("/api/accounts/{id:guid}/orders", (Guid id, AuthService auth, AppStore store, HttpContext ctx) => { var u=auth.CurrentUser(ctx); if (u is null) return UnauthorizedResult(); if(!store.State.Accounts.Any(x=>x.Id==id&&x.UserId==u.Id)) return Results.NotFound(); return Results.Ok(store.State.Orders.Where(x=>x.AccountId==id).OrderByDescending(x=>x.CreatedAt)); });
app.MapGet("/api/accounts/{id:guid}/ledger", (Guid id, AuthService auth, AppStore store, HttpContext ctx) => { var u=auth.CurrentUser(ctx); if (u is null) return UnauthorizedResult(); if(!store.State.Accounts.Any(x=>x.Id==id&&x.UserId==u.Id)) return Results.NotFound(); return Results.Ok(store.State.Ledger.Where(x=>x.AccountId==id).OrderByDescending(x=>x.CreatedAt)); });
app.MapGet("/api/accounts/{id:guid}/history", (Guid id, AuthService auth, TradingService trading, HttpContext ctx) => { var u=auth.CurrentUser(ctx); if(u is null)return UnauthorizedResult();try{return Results.Ok(trading.GetHistory(u.Id,id));}catch{return Results.NotFound();} });
app.MapGet("/api/accounts/{id:guid}/risk", (Guid id, AuthService auth, TradingService trading, HttpContext ctx) => { var u=auth.CurrentUser(ctx); if(u is null)return UnauthorizedResult();try{return Results.Ok(trading.GetRisk(u.Id,id));}catch{return Results.NotFound();} });
app.MapGet("/api/risk-sandbox/scenarios", (RiskSandboxService sandbox) => Results.Ok(sandbox.GetScenarios()));
app.MapPost("/api/accounts/{id:guid}/stress-test", (Guid id, StressTestRequest request, AuthService auth, RiskSandboxService sandbox, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    try{return Results.Ok(sandbox.Run(user.Id,id,request));}catch(KeyNotFoundException e){return Results.NotFound(new { error=e.Message });}
});
app.MapGet("/api/growth/principle-templates", (InvestorGrowthService growth) => Results.Ok(growth.GetTemplates()));
app.MapGet("/api/accounts/{id:guid}/growth-report", (Guid id, AuthService auth, InvestorGrowthService growth, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    try{return Results.Ok(growth.Build(user.Id,id));}catch(KeyNotFoundException){return Results.NotFound(new { error="Account not found" });}
});
app.MapPost("/api/accounts/{id:guid}/principles", async (Guid id, CreateTradingPrincipleRequest request, AuthService auth, InvestorGrowthService growth, AuditService audit, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    try
    {
        var rule=await growth.CreateAsync(user.Id,id,request);
        await audit.WriteAsync(user.Id,"PRINCIPLE_CREATE","TRADING_PRINCIPLE",rule.Id.ToString(),$"{rule.Code}|{rule.Threshold}");
        return Results.Created($"/api/accounts/{id}/principles/{rule.Id}",rule);
    }
    catch(KeyNotFoundException){return Results.NotFound(new { error="Account not found" });}
    catch(ArgumentException e){return Results.BadRequest(new { error=e.Message });}
    catch(InvalidOperationException e){return Results.Conflict(new { error=e.Message });}
});
app.MapDelete("/api/accounts/{id:guid}/principles/{principleId:guid}", async (Guid id, Guid principleId, AuthService auth, InvestorGrowthService growth, AuditService audit, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    if(!await growth.DeleteAsync(user.Id,id,principleId))return Results.NotFound();
    await audit.WriteAsync(user.Id,"PRINCIPLE_DELETE","TRADING_PRINCIPLE",principleId.ToString(),id.ToString());
    return Results.NoContent();
});
app.MapGet("/api/learning/cases", (AuthService auth, LearningCaseService learning, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);return user is null?UnauthorizedResult():Results.Ok(learning.GetCatalog(user.Id));
});
app.MapGet("/api/learning/cases/{code}", (string code, AuthService auth, LearningCaseService learning, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    try{return Results.Ok(learning.Get(user.Id,code));}catch(KeyNotFoundException){return Results.NotFound(new { error="Case not found" });}
});
app.MapGet("/api/learning/progress", (AuthService auth, LearningCaseService learning, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);return user is null?UnauthorizedResult():Results.Ok(learning.GetProgress(user.Id));
});
app.MapPost("/api/learning/cases/{code}/attempts", async (string code, CreateLearningAttemptRequest request, AuthService auth, LearningCaseService learning, AuditService audit, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    try
    {
        var attempt=await learning.SubmitAsync(user.Id,code,request);
        await audit.WriteAsync(user.Id,"LEARNING_DECISION_LOCK","LEARNING_CASE",attempt.Id.ToString(),$"{attempt.CaseCode}|{attempt.Decision}|{attempt.ProcessScore}");
        return Results.Created($"/api/learning/attempts/{attempt.Id}",attempt);
    }
    catch(KeyNotFoundException e){return Results.NotFound(new { error=e.Message });}
    catch(ArgumentException e){return Results.BadRequest(new { error=e.Message });}
    catch(InvalidOperationException e){return Results.Conflict(new { error=e.Message });}
});
app.MapPost("/api/learning/attempts/{attemptId:guid}/reveal", async (Guid attemptId, AuthService auth, LearningCaseService learning, AuditService audit, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    try
    {
        var result=await learning.RevealAsync(user.Id,attemptId);
        await audit.WriteAsync(user.Id,"LEARNING_OUTCOME_REVEAL","LEARNING_CASE",attemptId.ToString(),result.Code);
        return Results.Ok(result);
    }
    catch(KeyNotFoundException e){return Results.NotFound(new { error=e.Message });}
});
app.MapPost("/api/accounts/{id:guid}/orders", async (Guid id, PlaceOrderRequest request, AuthService auth, TradingService trading, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx); if (user is null) return UnauthorizedResult();
    var result=await trading.PlaceAsync(user.Id,id,request);
    return result.Error is null ? Results.Created($"/api/orders/{result.Order!.Id}", result.Order) : Results.BadRequest(new { error=result.Error });
});
app.MapDelete("/api/orders/{id:guid}", async (Guid id, AuthService auth, TradingService trading, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx); if (user is null) return UnauthorizedResult();
    var error=await trading.CancelAsync(user.Id,id);
    return error is null ? Results.NoContent() : Results.BadRequest(new { error });
});

app.MapGet("/api/strategies/templates", () => Results.Ok(new[]
{
    new { Code="BUY_HOLD", Risk="MEDIUM", ShortWindow=5, LongWindow=20, DescriptionKey="strategy.buyHoldDesc" },
    new { Code="SMA_CROSS", Risk="MEDIUM", ShortWindow=10, LongWindow=30, DescriptionKey="strategy.smaDesc" },
    new { Code="MOMENTUM", Risk="HIGH", ShortWindow=5, LongWindow=20, DescriptionKey="strategy.momentumDesc" }
}));
app.MapPost("/api/backtests", (BacktestRequest request, BacktestService backtests) =>
{
    try { return Results.Ok(backtests.Run(request)); }
    catch (KeyNotFoundException) { return Results.NotFound(new { error="Instrument not found" }); }
});
app.MapGet("/api/accounts/{id:guid}/notes", (Guid id, AuthService auth, AppStore store, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx); if(user is null)return UnauthorizedResult();
    if(!store.State.Accounts.Any(x=>x.Id==id&&x.UserId==user.Id))return Results.NotFound();
    return Results.Ok(store.State.TradeNotes.Where(x=>x.AccountId==id).OrderByDescending(x=>x.CreatedAt));
});
app.MapPost("/api/accounts/{id:guid}/notes", async (Guid id, CreateTradeNoteRequest request, AuthService auth, AppStore store, IMarketDataProvider market, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx); if(user is null)return UnauthorizedResult();
    if(!store.State.Accounts.Any(x=>x.Id==id&&x.UserId==user.Id))return Results.NotFound();
    if(market.Find(request.InstrumentId) is null)return Results.BadRequest(new { error="Instrument not found" });
    if(string.IsNullOrWhiteSpace(request.Thesis)||request.Thesis.Length>2000)return Results.BadRequest(new { error="Thesis is required and must be under 2000 characters" });
    var note=new TradeNote { AccountId=id,UserId=user.Id,InstrumentId=request.InstrumentId,Thesis=request.Thesis.Trim(),Emotion=request.Emotion.Trim(),Review=request.Review?.Trim() };
    await store.WriteAsync(s=>{s.TradeNotes.Add(note);return note;});
    return Results.Created($"/api/accounts/{id}/notes/{note.Id}",note);
});
app.MapGet("/api/leaderboard", (AppStore store) =>
{
    var rows=store.State.Accounts.Select(a=>
    {
        var owner=store.State.Users.SingleOrDefault(x=>x.Id==a.UserId);
        var equity=store.State.PortfolioSnapshots.Where(x=>x.AccountId==a.Id).OrderByDescending(x=>x.CapturedAt).FirstOrDefault()?.TotalEquity??a.Cash;
        var returnPercent=a.InitialCash==0?0:Math.Round((equity-a.InitialCash)/a.InitialCash*100,2);
        return new { AccountId=a.Id,AccountName=a.Name,DisplayName=owner?.DisplayName??"Anonymous",Strategy=a.StrategyName,ReturnPercent=returnPercent,TotalEquity=equity,BaseCurrency=a.BaseCurrency,CreatedAt=a.CreatedAt };
    }).OrderByDescending(x=>x.ReturnPercent).Take(50).Select((x,index)=>new { Rank=index+1,x.AccountId,x.AccountName,x.DisplayName,x.Strategy,x.ReturnPercent,x.TotalEquity,x.BaseCurrency,x.CreatedAt });
    return Results.Ok(rows);
});

app.MapGet("/api/watchlist", (AuthService auth, AppStore store, IMarketDataProvider market, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    var rows=store.State.Watchlist.Where(x=>x.UserId==user.Id).OrderByDescending(x=>x.CreatedAt).Select(x=>new { Item=x,Instrument=market.Find(x.InstrumentId),Quote=market.GetQuote(x.InstrumentId) });
    return Results.Ok(rows);
});
app.MapPost("/api/watchlist/{instrumentId}", async (string instrumentId, AuthService auth, AppStore store, IMarketDataProvider market, AuditService audit, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    if(market.Find(instrumentId) is null)return Results.NotFound(new { error="Instrument not found" });
    var existing=store.State.Watchlist.SingleOrDefault(x=>x.UserId==user.Id&&x.InstrumentId==instrumentId);
    if(existing is not null)return Results.Ok(existing);
    var item=new WatchlistItem { UserId=user.Id,InstrumentId=instrumentId };
    await store.WriteAsync(s=>{s.Watchlist.Add(item);return item;});await audit.WriteAsync(user.Id,"WATCHLIST_ADD","INSTRUMENT",instrumentId);
    return Results.Created($"/api/watchlist/{instrumentId}",item);
});
app.MapDelete("/api/watchlist/{instrumentId}", async (string instrumentId, AuthService auth, AppStore store, AuditService audit, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    var removed=await store.WriteAsync(s=>s.Watchlist.RemoveAll(x=>x.UserId==user.Id&&x.InstrumentId==instrumentId));
    if(removed>0)await audit.WriteAsync(user.Id,"WATCHLIST_REMOVE","INSTRUMENT",instrumentId);
    return Results.NoContent();
});
app.MapGet("/api/alerts", (AuthService auth, AppStore store, IMarketDataProvider market, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    return Results.Ok(store.State.PriceAlerts.Where(x=>x.UserId==user.Id).OrderByDescending(x=>x.CreatedAt).Select(x=>new { Alert=x,Instrument=market.Find(x.InstrumentId),Quote=market.GetQuote(x.InstrumentId) }));
});
app.MapPost("/api/alerts", async (CreatePriceAlertRequest request, AuthService auth, AppStore store, IMarketDataProvider market, AuditService audit, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    if(market.Find(request.InstrumentId) is null)return Results.BadRequest(new { error="Instrument not found" });
    var direction=request.Direction.ToUpperInvariant();if(direction is not ("ABOVE" or "BELOW")||request.TargetPrice<=0)return Results.BadRequest(new { error="Invalid alert" });
    var alert=new PriceAlert { UserId=user.Id,InstrumentId=request.InstrumentId,Direction=direction,TargetPrice=request.TargetPrice };
    await store.WriteAsync(s=>{s.PriceAlerts.Add(alert);return alert;});await audit.WriteAsync(user.Id,"ALERT_CREATE","PRICE_ALERT",alert.Id.ToString(),request.InstrumentId);
    return Results.Created($"/api/alerts/{alert.Id}",alert);
});
app.MapDelete("/api/alerts/{id:guid}", async (Guid id, AuthService auth, AppStore store, AuditService audit, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    var removed=await store.WriteAsync(s=>s.PriceAlerts.RemoveAll(x=>x.Id==id&&x.UserId==user.Id));if(removed==0)return Results.NotFound();
    await audit.WriteAsync(user.Id,"ALERT_DELETE","PRICE_ALERT",id.ToString());return Results.NoContent();
});
app.MapGet("/api/notifications", (AuthService auth, AppStore store, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    var rows=store.State.Notifications.Where(x=>x.UserId==user.Id).OrderByDescending(x=>x.CreatedAt).Take(100).ToList();
    return Results.Ok(new { Unread=rows.Count(x=>!x.IsRead),Items=rows });
});
app.MapPost("/api/notifications/read", async (AuthService auth, AppStore store, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();
    await store.WriteAsync(s=>{foreach(var n in s.Notifications.Where(x=>x.UserId==user.Id))n.IsRead=true;return true;});return Results.NoContent();
});
app.MapGet("/api/admin/overview", (AuthService auth, AppStore store, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();if(!user.IsAdmin)return Results.Forbid();
    return Results.Ok(new { Users=store.State.Users.Count,Accounts=store.State.Accounts.Count,Orders=store.State.Orders.Count,ActiveAlerts=store.State.PriceAlerts.Count(x=>x.IsActive),AuditLogs=store.State.AuditLogs.Count,Notifications=store.State.Notifications.Count,ServerTime=DateTimeOffset.UtcNow,StorageMode="JSON_SINGLE_INSTANCE",DataMode="DEMO" });
});
app.MapGet("/api/admin/audit", (int? take, AuthService auth, AppStore store, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();if(!user.IsAdmin)return Results.Forbid();
    var limit=Math.Clamp(take??100,1,500);var rows=store.State.AuditLogs.OrderByDescending(x=>x.CreatedAt).Take(limit).Select(x=>new { Log=x,User=store.State.Users.SingleOrDefault(u=>u.Id==x.UserId)?.DisplayName });
    return Results.Ok(rows);
});
app.MapGet("/api/admin/data-center", (AuthService auth, ISecurityMasterService securityMaster, HttpContext ctx) =>
{
    var user=auth.CurrentUser(ctx);if(user is null)return UnauthorizedResult();if(!user.IsAdmin)return Results.Forbid();
    return Results.Ok(BuildDataCenter(securityMaster));
});

app.MapFallbackToFile("index.html");
app.Run();
