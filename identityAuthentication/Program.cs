using identityAuthentication.Components;
using identityAuthentication.Components.Account;
using identityAuthentication.Data;
using identityAuthentication.Services; // 1. Adicionar o using para o novo serviço
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ==========================
// 🔧 Configuração do Banco
// ==========================
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddDatabaseDeveloperPageExceptionFilter();

// ==========================
// 🔐 Configuração do Identity
// ==========================

// Aqui é importante usar AddIdentity (ou AddDefaultIdentity com AddRoles)
// para que o sistema reconheça e carregue os papéis (roles) corretamente.
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.SignIn.RequireConfirmedAccount = false; // ou true se quiser exigir confirmação por email
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

// ==========================================
// 🤖 2. Configuração do Cliente HTTP para IA (OpenAI / ChatGPT)
// ==========================================
builder.Services.AddHttpClient("OpenAI", client =>
{
    // BaseAddress do OpenAI (usado para chamadas à API)
    client.BaseAddress = new Uri("https://api.openai.com/");
    // Nota: a chave de API será adicionada por requisição no serviço por segurança
});

// 3. Registrar o serviço de Chat baseado no OpenAI (gpt-3.5-turbo)
builder.Services.AddScoped<ChatGptService>();
// ==========================================


// 🔸 Essa linha garante que as roles sejam adicionadas nas claims do cookie de autenticação
builder.Services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>>();

// ==========================
// 🧩 Configuração de Autenticação Blazor
// ==========================
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<IdentityUserAccessor>();
builder.Services.AddScoped<IdentityRedirectManager>();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

builder.Services.AddSingleton<IEmailSender<ApplicationUser>, IdentityNoOpEmailSender>();

// ==========================
// 🚀 Construção do App
// ==========================
var app = builder.Build();

// ==========================
// 🌐 Pipeline HTTP
// ==========================
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// Endpoints adicionais do Identity (login, logout, registro, etc)
app.MapAdditionalIdentityEndpoints();

// Endpoint temporário de teste para validar ChatGptService via HTTP
app.MapGet("/api/test-chat", async (string prompt, identityAuthentication.Services.ChatGptService chat) =>
{
    if (string.IsNullOrWhiteSpace(prompt))
        return Results.BadRequest(new { error = "prompt is required" });

    var resp = await chat.GerarRespostaSimplesAsync(prompt);
    return Results.Ok(new { response = resp });
});

app.Run();