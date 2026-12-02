using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TdsTecnologia2027.Web.Data;

var builder = WebApplication.CreateBuilder(args);

// Banco de dados SQLite (arquivo local, gratuito e sem servidor separado).
// O caminho é resolvido conforme o ambiente: pasta persistente no Azure
// (%HOME%\data) ou App_Data localmente.
var connectionString = ConnectionStringResolver.Resolve(builder.Environment);
Console.WriteLine($"[TDS] SQLite: {connectionString}");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));

// Serviço de envio de e-mail via Microsoft Graph (Office 365).
// Configuração fica na tabela ConfiguracaoEmail, editável em Admin → Configurações.
// Scoped porque depende do ApplicationDbContext.
builder.Services.AddScoped<TdsTecnologia2027.Web.Services.IEmailSender,
    TdsTecnologia2027.Web.Services.EmailSender>();

// Carrinho de compras (loja de cursos online) — guardado na sessão do visitante.
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache(); // usado pelo AntiSpamService (limite por IP)
builder.Services.AddScoped<TdsTecnologia2027.Web.Services.AntiSpamService>();
builder.Services.AddScoped<TdsTecnologia2027.Web.Services.CarrinhoService>();
builder.Services.AddScoped<TdsTecnologia2027.Web.Services.CupomService>();

// Loja / pagamento (InfinitePay) e liberação de acesso (compra e vouchers).
builder.Services.AddHttpClient();
builder.Services.AddScoped<TdsTecnologia2027.Web.Services.InfinitePayService>();
builder.Services.AddScoped<TdsTecnologia2027.Web.Services.ConversaoServerService>();
builder.Services.AddScoped<TdsTecnologia2027.Web.Services.MatriculaService>();
builder.Services.AddScoped<TdsTecnologia2027.Web.Services.AcessoService>();

// Certificados (PDF via QuestPDF — licença Community, gratuita).
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
builder.Services.AddScoped<TdsTecnologia2027.Web.Services.CertificadoService>();

// Fonte manuscrita para a assinatura do certificado (Great Vibes).
var fonteAssinatura = Path.Combine(builder.Environment.ContentRootPath, "wwwroot", "fonts", "GreatVibes-Regular.ttf");
if (File.Exists(fonteAssinatura))
{
    using var fonteStream = File.OpenRead(fonteAssinatura);
    QuestPDF.Drawing.FontManager.RegisterFontFromStream(fonteStream);
}
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromDays(7);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true; // carrinho é essencial, não exige consentimento de cookie
    options.Cookie.Name = "tds_carrinho";
});

// ASP.NET Core Identity
builder.Services.AddDefaultIdentity<IdentityUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequiredLength = 8;
})
.AddRoles<IdentityRole>()
.AddEntityFrameworkStores<ApplicationDbContext>();

// Cookie de autenticação da ADMINISTRAÇÃO (ASP.NET Identity / AspNetUsers).
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Identity/Account/Login";
    options.LogoutPath = "/Identity/Account/Logout";
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";
    options.Cookie.Name = "tds_admin";
});

// Cookie de autenticação dos ALUNOS — SEPARADO do admin, ambiente próprio.
// Alunos autenticam contra a tabela Alunos (SenhaHash), nunca no AspNetUsers.
// Ter dois cookies distintos permite estar logado como admin e como aluno ao
// mesmo tempo, sem um login interferir no outro.
builder.Services.AddAuthentication().AddCookie("Aluno", options =>
{
    options.LoginPath = "/Aluno/Entrar";
    options.LogoutPath = "/Aluno/Sair";
    options.AccessDeniedPath = "/Aluno/Entrar";
    options.Cookie.Name = "tds_aluno";
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.SlidingExpiration = true;
});

// Hasher de senha dos alunos (mesmo algoritmo do Identity → hashes compatíveis).
builder.Services.AddScoped<IPasswordHasher<TdsTecnologia2027.Web.Models.Aluno>,
    PasswordHasher<TdsTecnologia2027.Web.Models.Aluno>>();

// Política de acesso "somente Master".
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("SomenteMaster", p => p.RequireRole("Master"));
});

// MVC com suporte a Areas
var mvcBuilder = builder.Services.AddControllersWithViews();
var razorPagesBuilder = builder.Services.AddRazorPages(options =>
{
    // Desabilita o auto-cadastro público: a página de registro padrão do Identity
    // só pode ser acessada por um Master. A criação de usuários é feita em
    // Admin → Usuários.
    options.Conventions.AuthorizeAreaPage("Identity", "/Account/Register", "SomenteMaster");
    options.Conventions.AuthorizeAreaPage("Identity", "/Account/RegisterConfirmation", "SomenteMaster");
});

// Em desenvolvimento, recompila as views Razor on-the-fly (sem precisar rebuild).
if (builder.Environment.IsDevelopment())
{
    mvcBuilder.AddRazorRuntimeCompilation();
    razorPagesBuilder.AddRazorRuntimeCompilation();
}

var app = builder.Build();

// Aplicar migrations e seed na inicialização.
// O MySQL no Aplicativo pode demorar alguns segundos para ficar disponível após o boot
// do App Service, então tentamos várias vezes antes de desistir. Mesmo que falhe, a
// aplicação continua subindo (o site carrega) para que possamos ler os logs.
using (var scope = app.Services.CreateScope())
{
    const int maxTentativas = 10;
    for (var tentativa = 1; tentativa <= maxTentativas; tentativa++)
    {
        try
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Console.WriteLine($"[TDS] Tentativa {tentativa}/{maxTentativas}: aplicando migrations...");
            db.Database.Migrate();
            await SeedData.InitializeAsync(scope.ServiceProvider, builder.Configuration);
            Console.WriteLine("[TDS] Migrations e seed concluídos com sucesso.");
            break;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[TDS] Falha na tentativa {tentativa}/{maxTentativas}: {ex.Message}");
            if (tentativa == maxTentativas)
            {
                Console.WriteLine("[TDS] ERRO: não foi possível conectar ao MySQL após várias tentativas. " +
                                  "A aplicação vai subir mesmo assim para permitir leitura dos logs.");
                break;
            }
            await Task.Delay(TimeSpan.FromSeconds(5));
        }
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseDefaultFiles(); // serve index.html em pastas como /curso/{slug}/ (hotsites)
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

// Área do Aluno: /Aluno cai em Home/Index (dashboard "Meus Cursos").
app.MapAreaControllerRoute(
    name: "alunoArea",
    areaName: "Aluno",
    pattern: "Aluno/{controller=Home}/{action=Index}/{id?}");

// Rota da área Admin (e demais áreas)
app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Cursos}/{action=Index}/{id?}");

// Rota padrão
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

// Razor Pages para Identity
app.MapRazorPages();

app.Run();
