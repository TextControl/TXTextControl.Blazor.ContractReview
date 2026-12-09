using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using System.Security.Claims;
using TXTextControl.Web;
using TXTextControl.Web.DocumentEditor.Backend;
using TXTextControl.Blazor.ContractReview.Services;
using TXTextControl.Blazor.ContractReview.Components;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddRazorComponents().AddInteractiveServerComponents()
    .AddHubOptions(options => options.MaximumReceiveMessageSize = 14_000_000);
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddSingleton<ReviewStore>();
builder.Services.AddAntiforgery(options => options.HeaderName = "X-CSRF-TOKEN");
builder.Services.AddAuthentication("sample").AddCookie("sample", options =>
{
    options.Cookie.Name = "TextControl.blazor-review";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = 401;
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorization();
builder.Services.Configure<DocumentEditorWorkerOptions>(options =>
{
    options.ListenAddress = "127.0.0.1";
    options.Port = 4311;
});
builder.Services.AddHostedService<DocumentEditorWorkerManager>();

var app = builder.Build();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.UseWebSockets();
// Authenticate the editor transport as well as the document endpoints.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/TXWebSocket"))
    {
        if (context.User.Identity?.IsAuthenticated != true) { context.Response.StatusCode = 401; return; }
        var origin = context.Request.Headers.Origin.ToString();
        if (context.WebSockets.IsWebSocketRequest && (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Authority != context.Request.Host.Value))
        { context.Response.StatusCode = 403; return; }
    }
    await next();
});
app.UseTXWebSocketMiddleware("127.0.0.1", 4311);
// Local test identities only. Replace this route with your application's Identity/OIDC sign-in.
app.MapGet("/demo/sign-in/{role}", async (string role, HttpContext context) =>
{
    if (!app.Environment.IsDevelopment() || context.Connection.RemoteIpAddress is not { } address || !System.Net.IPAddress.IsLoopback(address))
        return Results.NotFound();
    if (role is not ("reviewer" or "approver")) return Results.BadRequest();
    var claims = new[]
    {
        new Claim(ClaimTypes.NameIdentifier, "demo-" + role),
        new Claim(ClaimTypes.Name, role == "approver" ? "Morgan Approver" : "Alex Reviewer"),
        new Claim(ClaimTypes.Role, role)
    };
    await context.SignInAsync("sample", new ClaimsPrincipal(new ClaimsIdentity(claims, "sample")));
    return Results.Redirect("/");
});
app.MapGet("/api/session", (HttpContext context, IAntiforgery csrf) =>
    Results.Ok(new { name = context.User.Identity!.Name, token = csrf.GetAndStoreTokens(context).RequestToken })).RequireAuthorization();
app.MapControllers().RequireAuthorization();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode().RequireAuthorization();
app.Run();
