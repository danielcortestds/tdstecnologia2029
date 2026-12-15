using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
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
builder.Services.AddMemoryCache(); // usado pelo AntiSpamService (limite por IP) e PrecoHotsiteService
builder.Services.AddScoped<TdsTecnologia2027.Web.Services.AntiSpamService>();
builder.Services.AddScoped<TdsTecnologia2027.Web.Services.PrecoHotsiteService>();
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

// ── Atribuição de primeiro toque (UTM 30d + fbclid/fbc 90d) ───────────────────
// Grava, na 1ª página de entrada (só quando ainda não existe — first-touch), em
// cookies first-party HttpOnly (só o servidor lê; o GTM continua lendo a URL):
//  • tds_utm: os utm_* da origem da campanha, p/ o dashboard de vendas.
//  • tds_fbc: o fbc do Meta (fb.1.<ms da entrada>.<fbclid>). Como o fbclid fica na
//    página de ENTRADA e não chega ao checkout, sem isso o fbc ia vazio em quase
//    toda compra; agora o envio pelo servidor (CAPI) casa a venda com o anúncio.
// Cobre hotsites estáticos e páginas dinâmicas.
app.Use(async (context, next) =>
{
    var req = context.Request;
    if (HttpMethods.IsGet(req.Method))
    {
        if (!req.Cookies.ContainsKey("tds_utm"))
        {
            var utm = new Dictionary<string, string>();
            foreach (var chave in new[] { "utm_source", "utm_medium", "utm_campaign", "utm_content", "utm_term" })
                if (req.Query.TryGetValue(chave, out var v) && !string.IsNullOrWhiteSpace(v))
                    utm[chave] = v.ToString();
            if (utm.Count > 0)
            {
                var json = System.Text.Json.JsonSerializer.Serialize(utm);
                if (json.Length <= 1500)
                    context.Response.Cookies.Append("tds_utm", json, new CookieOptions
                    {
                        HttpOnly = true,
                        IsEssential = true,
                        Secure = true,
                        SameSite = SameSiteMode.Lax,
                        MaxAge = TimeSpan.FromDays(30)
                    });
            }
        }

        if (!req.Cookies.ContainsKey("tds_fbc")
            && req.Query.TryGetValue("fbclid", out var fbclid)
            && !string.IsNullOrWhiteSpace(fbclid))
        {
            var id = fbclid.ToString();
            if (id.Length <= 400)
            {
                var fbc = $"fb.1.{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.{id}";
                context.Response.Cookies.Append("tds_fbc", fbc, new CookieOptions
                {
                    HttpOnly = true,
                    IsEssential = true,
                    Secure = true,
                    SameSite = SameSiteMode.Lax,
                    MaxAge = TimeSpan.FromDays(90)
                });
            }
        }
    }
    await next();
});

// ── Hotsites com preço dinâmico ───────────────────────────────────────────────
// Antes do servidor de arquivos estáticos: para /curso/.../ (e /index.html),
// lê o index.html, injeta os preços do banco (PrecoHotsiteService) e serve.
// Qualquer falha cai no next() e o arquivo é servido estático (preço autoral).
app.Use(async (context, next) =>
{
    var req = context.Request;
    if (!HttpMethods.IsGet(req.Method) && !HttpMethods.IsHead(req.Method))
    {
        await next();
        return;
    }

    var path = req.Path.Value ?? string.Empty;
    var m = System.Text.RegularExpressions.Regex.Match(
        path, @"^/curso/(?<rel>[A-Za-z0-9/_-]+?)/(?:index\.html)?$");
    if (!m.Success || path.Contains("..", StringComparison.Ordinal))
    {
        await next();
        return;
    }

    try
    {
        var webRoot = app.Environment.WebRootPath;
        var fisico = System.IO.Path.GetFullPath(
            System.IO.Path.Combine(webRoot, "curso", m.Groups["rel"].Value, "index.html"));
        var baseCurso = System.IO.Path.GetFullPath(System.IO.Path.Combine(webRoot, "curso"));
        if (!fisico.StartsWith(baseCurso, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(fisico))
        {
            await next();
            return;
        }

        // Conteúdo do arquivo em cache curto (recarrega a cada deploy, que reinicia o app).
        var cache = context.RequestServices.GetRequiredService<IMemoryCache>();
        var chaveHtml = "hotsitehtml:" + fisico;
        if (!cache.TryGetValue(chaveHtml, out string? html) || html is null)
        {
            html = await System.IO.File.ReadAllTextAsync(fisico);
            cache.Set(chaveHtml, html, TimeSpan.FromMinutes(5));
        }

        var slug = TdsTecnologia2027.Web.Services.PrecoHotsiteService.ExtrairSlug(html);
        if (string.IsNullOrEmpty(slug))
        {
            await next(); // sem data-curso: deixa o estático servir inalterado
            return;
        }

        var svc = context.RequestServices.GetRequiredService<TdsTecnologia2027.Web.Services.PrecoHotsiteService>();
        var mapa = await svc.ObterMapaAsync();
        mapa.TryGetValue(slug, out var preco);
        var saida = svc.Injetar(html, slug, preco);

        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "public, max-age=60";
        await context.Response.WriteAsync(saida);
    }
    catch
    {
        if (!context.Response.HasStarted)
            await next(); // qualquer erro: serve o arquivo estático (preço autoral)
    }
});

app.UseDefaultFiles(); // serve index.html em pastas como /curso/{slug}/ (hotsites)
// Registra MIME de legenda (.vtt não está no mapa padrão -> UseStaticFiles dava 404
// nas legendas dos vídeos promocionais). Agora as legendas dos hotsites são servidas.
var provedorTipos = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
provedorTipos.Mappings[".vtt"] = "text/vtt";
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = provedorTipos });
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
