using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Fiora.Data;
using Fiora.Domain.Entities;
using Fiora.Infrastructure.Json;
using Fiora.Models;
using Fiora.Services.Implementatios;
using Fiora.Services.Tracking;
using Fiora.Services.Interfaces;
using Xunit;

namespace Fiora.Consumption.Tests;

public sealed class InvoiceTrackingTests : IDisposable
{
    private sealed class Factory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        public AppDbContext CreateDbContext() => new(options);
    }
    private sealed class Env : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    private const string Board = "100000000000000000000001";
    private const string Source = "100000000000000000000004";
    private const string Id = "100000000000000000000002";
    private const string NewId = "100000000000000000000005";
    private sealed class Transport : HttpMessageHandler
    {
        public bool Fail;
        public bool Ambiguous;
        public int Uploads;
        public bool Checked;
        public bool Away;
        public bool Archived;
        public bool Returned;
        public bool Replaced;
        public bool Gone;
        public bool Other;
        public HttpStatusCode? DirectFailure;
        public object[]? Attachments;
        public string[] Labels = [];
        public string[] Items = [];
        public readonly List<string> Deleted = [];
        public HttpStatusCode DeleteStatus = HttpStatusCode.OK;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            if (req.Method == HttpMethod.Delete)
            {
                const string prefix = "/1/cards/"+Id+"/attachments/";
                Assert.StartsWith(prefix,req.RequestUri!.AbsolutePath);
                if (DeleteStatus != HttpStatusCode.OK) return Task.FromResult(new HttpResponseMessage(DeleteStatus));
                Deleted.Add(req.RequestUri.AbsolutePath[prefix.Length..]);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { limits = new { } }) });
            }
            if (req.Method == HttpMethod.Post)
            {
                Assert.Equal("/1/cards/"+Id+"/attachments",req.RequestUri!.AbsolutePath);
                Assert.Equal(2,Assert.IsType<MultipartFormDataContent>(req.Content).Count());
                Uploads++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(
                    new {id = "b00000000000000000000000", name = "Nota.pdf", isUpload = true, bytes = 10}) });
            }
            Assert.Equal(HttpMethod.Get,req.Method);
            if (Fail) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
            object OtherCard() => new { id = "100000000000000000000009", name = "NF 9999 - OUTRO FORNECEDOR", idBoard = Board,
                shortUrl = "https://trello.com/c/efgh5678", desc = "", idList = Source, closed = false, isTemplate = false,
                checklists = Array.Empty<object>(), attachments = Array.Empty<object>() };
            object Card(string id) => new { id, name = "NF 2849 - TESTE", idBoard = Board, shortUrl = "https://trello.com/c/abcd1234",
                desc = "Fornecedor: TESTE\nNF-e 2849 · Série 1", idList = Away ? "end" : Source, closed = Archived, isTemplate = false,
                labels = Labels.Select(name => new { id = "label", name, color = "red" }).ToArray(),
                checklists = new[] { new { name = "Documentos",checkItems = Items.Prepend("NF assinada").Select(name =>
                    new { id = "item", name, state = Checked ? "complete" : "incomplete" }).ToArray() } },
                attachments = Attachments ?? new object[] {
                    new { id = "a",name = "Boleto 2849.pdf",isUpload = true,bytes = 2024,mimeType = "application/pdf" } } };
            object Move(int i, string from, string to) => new { id = "move"+i, date = DateTimeOffset.UtcNow.AddDays(-4+i),
                data = new { board = new { id = Board },card = new { id = Id },listBefore = new {id = from},listAfter = new {id = to} } };
            if (req.RequestUri!.AbsolutePath == "/1/cards/"+Id && DirectFailure.HasValue)
                return Task.FromResult(new HttpResponseMessage(DirectFailure.Value));
            object body = req.RequestUri!.AbsolutePath switch {
                "/1/boards/"+Board => new { id = Board,name = "Teste",shortLink = "aaaabbbb",closed = false,
                    lists = new[] { new { id = "end",name = "Destino",closed = false }, new {id = Source, name = "Origem", closed = false} },
                    members = Array.Empty<object>(), labels = Array.Empty<object>(), customFields = Array.Empty<object>() },
                "/1/cards/"+Id => Card(Id),
                "/1/lists/"+Source+"/cards" when Other => Away ? new[] { OtherCard() } : new[] { Card(Id), OtherCard() },
                "/1/cards/100000000000000000000009/actions" => Array.Empty<object>(),
                "/1/lists/"+Source+"/cards" => Gone ? Array.Empty<object>() : Replaced ? new[] { Card(NewId) } : Away ? Array.Empty<object>() : Ambiguous ? new[] { Card(Id),Card("100000000000000000000003") } : new[] { Card(Id) },
                "/1/cards/"+NewId+"/actions" => Array.Empty<object>(),
                "/1/cards/"+Id+"/actions" => Returned ? new[] {Move(1,Source,"end"),Move(2,"end",Source)} : Away ? new[] {Move(1,Source,"end")} : Array.Empty<object>(),
                _ => throw new InvalidOperationException()
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) });
        }
    }

    private readonly Factory db = new();
    private readonly string dir = Directory.CreateTempSubdirectory().FullName;
    private readonly TrackingClock clock;
    private readonly InvoiceRules rules;
    private readonly InvoiceRegister register;
    private readonly Transport transport = new();
    private readonly InvoiceSync sync;
    private readonly InvoiceDocuments documents;
    private readonly SigningStore vault;
    public InvoiceTrackingTests()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["Autentique:StoragePath"] = dir;
        var protection = new EphemeralDataProtectionProvider();
        clock = new(TimeProvider.System,config);
        rules = new(clock);
        register = new(db,protection,new SigningStore(config,protection,new Env()),config,clock,rules);
        var trello = new TrelloService(new HttpClient(transport){BaseAddress=new("https://api.trello.com/1/")},
            Options.Create(new TrelloOptions{BoardId=Board,ApiKey="test-key",ApiToken="test-token"}),new TrelloState(TimeProvider.System),TimeProvider.System);
        config["Tracking:SourceListId"]=Source;
        vault = new(config,protection,new Env());
        documents = new(db,trello,vault,config);
        sync = new(db,trello,clock,register,rules,new SyncGate(),config);
    }

    private InvoiceInput Input()
    {
        const string prefix = "3526111234567800019555001000002849112345678";
        var sum = prefix.Reverse().Select((c,i)=>(c-'0')*(i%8+2)).Sum();
        return new(prefix+((11-sum%11)%11%10),"2849","1","TESTE","12345678000195",clock.Today,100,"Autorizada",
            InvoiceRules.Extract("Contrato de gestão 44/2022",["15"],null,false),[new(clock.Today.AddDays(7),60),new(clock.Today.AddDays(-1),40)]);
    }
    private async Task<TrackingResult> Query(TrackingFilter? filter=null)
    {
        using var memory = new MemoryCache(new MemoryCacheOptions());
        return await new TrackingDashboard(db,clock,memory,new TrackingCache()).Query(filter ?? new(),default);
    }
    [Theory]
    [InlineData("Contrato de Gestão nº 00045/2022. Número da Cotação 1234567","1234567")]
    [InlineData("CONTRATO DE GESTAO N.º 045-2022; Pedido Apoio: 0012345","0012345")]
    [InlineData("contrato de gestao: 45.2022 0123456","0123456")]
    public void RecognizesRequiredStatements(string text,string quote)
    {
        var facts=InvoiceRules.Extract(text,[],null,false);
        Assert.Equal("45/2022",Assert.Single(facts.Contracts));
        Assert.Equal(quote,Assert.Single(facts.Quotes));
    }
    [Theory]
    [InlineData("CONTRATO DE GESTAO 45/2022")]
    [InlineData("Contrato de gestão nº 45 2022")]
    [InlineData("Contrato de Gestao N. 452022")]
    [InlineData("CONTRATODEGESTAO452022")]
    [InlineData("Contrato de gestão 0452022 cotação 1234567")]
    [InlineData("contrato 45 de 2022")]
    [InlineData("CG 45/22")]
    [InlineData("CG45-2022")]
    [InlineData("C.G. Nº 4522")]
    [InlineData("Cont. Gestão 045/2022")]
    [InlineData("Ref. 45/2022 - Hospital")]
    public void ReadsContractWrittenInAnyWay(string text)
    {
        var facts=InvoiceRules.Extract(text,[],null,false);
        Assert.Equal(InvoiceRules.ExpectedContract,Assert.Single(facts.Contracts));
        Assert.All(facts.Quotes,q=>Assert.Equal("1234567",q));
    }
    [Theory]
    [InlineData("Contrato de gestão 44/2022","44/2022")]
    [InlineData("CONTRATO 442023","44/2023")]
    [InlineData("Contrato 46 2022","46/2022")]
    public void ReadsOtherContractsAsDivergent(string text,string expected) =>
        Assert.Equal(expected,Assert.Single(InvoiceRules.Extract(text,[],null,false).Contracts));
    [Theory]
    [InlineData("Conta corrente 12345-1 agência 0001")]
    [InlineData("Contrato vigente em 2022")]
    [InlineData("Valor R$ 45,22 em 10/01/2022")]
    public void IgnoresNumbersThatAreNotTheContract(string text) =>
        Assert.Empty(InvoiceRules.Extract(text,[],null,false).Contracts);
    [Theory]
    [InlineData("Contrato","Contrato ausente","Confirmada","45/2022 não identificado em infCpl","Sem contrato 45/2022")]
    [InlineData("Contrato","Contrato divergente","Confirmada","Identificado 44/2022","Contrato 44/2022, não 45/2022")]
    [InlineData("Boleto","Verificar boleto","Possível","Item Boleto desmarcado","Falta o boleto")]
    [InlineData("Boleto","Verificar boleto","Não verificada","Anexos não verificados","Boleto não conferido")]
    [InlineData("Identificação","Conferir chave e possíveis duplicidades","Possível","Ficha criada pelo cartão do Trello. Importe o XML","Falta o XML")]
    public void SaysWhatIsMissingInFewWords(string kind,string description,string state,string evidence,string label) =>
        Assert.Equal(label,InvoiceRules.Label(kind,description,state,evidence));
    [Fact]
    public void RejectsUnrelatedNumbersAndFlagsConflicts()
    {
        Assert.Empty(InvoiceRules.Extract("Pedido interno 11223344 telefone de apoio 12345678 conta 11223344 cotação 123456789",[],null,false).Quotes);
        Assert.True(InvoiceRules.Extract("1234567 e 7654321",[],null,false).Ambiguous);
        Assert.True(InvoiceRules.Extract("Apoio 1234567 e cotação 9876543",[],null,false).Ambiguous);
    }
    [Theory]
    [InlineData("17","Chave PIX teste@example.invalid",false)]
    [InlineData("20","Pix",true)]
    [InlineData("18","Banco 001 Agência 0001 Conta 12345-1",false)]
    [InlineData("18","Banco 001 Agência 0001",true)]
    public void TransferAndPixNeverRequireSlip(string code,string content,bool missing)
    {
        var f=InvoiceRules.Extract(content,[code],null,false);
        var n=new Danfe { PaymentMode=f.Mode };
        rules.Evaluate(n,f);
        Assert.DoesNotContain(n.Issues,i=>i.Kind=="Boleto");
        Assert.Equal(missing,n.Issues.Any(i=>i.Kind=="Pagamento"));
        Assert.Contains(n.Issues,i=>i.Kind=="Cotação" && i.State==InvoiceRules.Unknown);
        Assert.Contains(n.Issues,i=>i.Description=="Contrato ausente");
    }
    [Theory]
    [InlineData(-1,"Vencida")][InlineData(0,"Crítica")][InlineData(3,"Crítica")][InlineData(4,"Alta")]
    [InlineData(7,"Alta")][InlineData(8,"Moderada")][InlineData(15,"Moderada")][InlineData(16,"Normal")][InlineData(null,"Indeterminada")]
    public void PriorityBoundaries(int? days,string expected) => Assert.Equal(expected,InvoiceRules.Priority(days,new()));

    [Fact]
    public async Task IdempotentImportAndCorrectionsSurviveReimport()
    {
        var x=Input();
        var item=await register.Import(x,"user","XML",default);
        var first=await register.Detail(item.Id,default);
        Assert.Contains(first.Issues,i=>i.Description=="Contrato divergente");
        Assert.Empty((await Query()).Rows);
        await sync.Run(null,default);
        Assert.Equal("Vencida",Assert.Single((await Query()).Rows).Priority);
        await register.Review(item.Id,new(2,"Carta de correção","Contrato","CC 1",clock.Today,null,null),"user",default);
        await register.Review(item.Id,new(3,"Parcela",null,"data corrigida",clock.Today.AddDays(10),first.Parts[0].Id,null),"admin",default);
        Assert.True((await register.Import(x,"user","XML",default)).Existing);
        Assert.Equal("Alta",Assert.Single((await Query()).Rows).Priority);
        var second=await register.Detail(item.Id,default);
        Assert.Contains(second.Issues,i=>i.Kind=="Contrato" && i.Resolver=="user" && i.Resolved!=null);
        Assert.Equal(x.Facts!.Text,second.Facts!.Text);
        var duplicate=await Assert.ThrowsAsync<TrackingException>(()=>register.Import(x with {Key=null},"user","Manual",default));
        Assert.Equal(409,duplicate.Status);
    }

    [Fact]
    public async Task DeletedCardIsRelinkedToTheNewCardOfTheSameInvoice()
    {
        var item=await register.Import(Input(),"user","XML",default);
        await sync.Run(null,default);
        Assert.Equal(Id,(await register.Detail(item.Id,default)).CardId);
        transport.Replaced=true;
        transport.DirectFailure=HttpStatusCode.NotFound;
        var result=await sync.Run(null,default);
        var detail=await register.Detail(item.Id,default);
        Assert.Equal(0,result.Failed);
        Assert.Equal(NewId,detail.CardId);
        Assert.Null(detail.Error);
    }

    [Fact]
    public async Task EmptySourceListNeverInfersPaymentAndBoardReadStillCounts()
    {
        var item=await register.Import(Input(),"user","XML",default);
        await sync.Run(null,default);
        var before=(await Query()).Success;
        transport.Gone=true;
        var result=await sync.Run(null,default);
        Assert.Equal(1,result.Failed);
        var detail=await register.Detail(item.Id,default);
        Assert.Equal(TrelloFlow.EmptyList,detail.Error);
        Assert.Null(detail.Paid);
        var panel=await Query();
        Assert.Single(panel.Rows);
        Assert.True(panel.Success > before);
        Assert.StartsWith("1 nota com problema",panel.Failure);
    }

    [Fact]
    public async Task FailuresAndAmbiguityDoNotInventMissingDocumentsOrAssignCards()
    {
        var item=await register.Import(Input(),"user","XML",default);
        transport.Fail=true;
        Assert.Equal(1,(await sync.Run(null,default)).Failed);
        var failed=await register.Detail(item.Id,default);
        Assert.Null(failed.Synced);
        Assert.Contains(failed.Issues,i=>i.Kind=="Boleto" && i.State==InvoiceRules.Unknown);
        transport.Fail=false;
        transport.Ambiguous=true;
        await sync.Run(null,default);
        var ambiguous=await register.Detail(item.Id,default);
        Assert.Null(ambiguous.CardId);
        Assert.Equal("Ambíguo",ambiguous.Stage);
        Assert.False(InvoiceSync.LooksLikeSlip(new("1","documento.pdf","application/pdf",200,true)));
        Assert.False(InvoiceSync.LooksLikeSlip(new("1","comprovante boleto.pdf","application/pdf",200,true)));
    }

    [Fact]
    public async Task MovementsAndManualCorrectionsRemainUniqueOnSync()
    {
        var item=await register.Import(Input(),"user","XML",default);
        await register.Review(item.Id,new(1,"Parcela",null,"corrigida",clock.Today.AddDays(5),1,null),"user",default);
        await register.Review(item.Id,new(2,"Resolver","Contrato","carta",null,null,null),"user",default);
        await sync.Run(null,default);
        Assert.Null((await Query()).Rows[0].Forwarded);
        transport.Away=true;
        await sync.Run(null,default);
        transport.Away=false;
        transport.Returned=true;
        await sync.Run(null,default);
        await sync.Run(null,default);
        var result=await register.Detail(item.Id,default);
        Assert.Equal(Id,result.CardId);
        Assert.Single(result.Events,e=>e.Kind=="Encaminhamento");
        Assert.Equal(TrelloFlow.Returned,result.Operation);
        Assert.Null(result.Paid);
        Assert.Contains(result.Parts,p=>p.Source=="Manual" && p.Due==clock.Today.AddDays(5));
        Assert.Contains(result.Issues,i=>i.Kind=="Contrato" && i.State==InvoiceRules.Closed);
        Assert.Contains(result.Issues,i=>i.Kind=="Boleto" && i.State==InvoiceRules.Closed);
        var metrics=(await Query()).Metrics.ToDictionary(m=>m.Id,m=>m.Value);
        Assert.Equal(1,metrics["sent"]);
        Assert.Equal(100,metrics["sentValue"]);
        Assert.Equal(100,metrics["openValue"]);
        Assert.Equal(1,metrics["open"]);
    }
    [Fact]
    public async Task ManualEntryRequiresVerifiedKeyAndKeepsItsReviewedFields()
    {
        var xml = Input();
        var entry = await register.Import(xml with {Key=null,Facts=null,Parts=[]},"operator","Manual",default);
        await Assert.ThrowsAsync<TrackingException>(()=>register.Import(xml,"operator","XML",default));
        await register.Review(entry.Id,new(1,"Chave",xml.Key,"conferida",null,null,null),"operator",default);
        await register.Review(entry.Id,new(2,"Modalidade","Pix","conferida",null,null,null),"operator",default);
        await register.Review(entry.Id,new(3,"Parcela",null,"conferida",clock.Today,null,100),"operator",default);
        await Assert.ThrowsAsync<TrackingException>(()=>register.Import(xml with {Total=101},"operator","XML",default));
        Assert.True((await register.Import(xml,"operator","XML",default)).Existing);
        var updated = await register.Detail(entry.Id,default);
        Assert.Equal("Pix",updated.Mode);
        Assert.Equal(clock.Today, Assert.Single(updated.Parts).Due);
        Assert.Equal(xml.Facts!.Text,updated.Facts!.Text);
        Assert.Empty((await Query()).Rows);
    }

    [Fact]
    public void CardKeyTakesPrecedenceAndConflictingKeysRequireReview()
    {
        var x=Input();
        var n=new Danfe {DanfeNumber=x.Number,AccessKey=x.Key,Supplier=new() {Name=x.Supplier,Cnpj=x.Cnpj}};
        var other=new string('1',44);
        var card=new TrackingCard(Id,"NF 2849 TESTE",other,"end","",false,[]);
        Assert.Null(new InvoiceSync.BoardIndex([card]).Match(n).Card);
        n.Series = "1";
        Assert.Null(new InvoiceSync.BoardIndex([card with {Description="Série 2"}]).Match(n).Card);
        var exact=card with {Title="Documento",Description=x.Key!};
        Assert.Equal(exact, new InvoiceSync.BoardIndex([card with {Description=""},exact]).Match(n).Card);
        Assert.True(new InvoiceSync.BoardIndex([exact with {Description=x.Key+" "+other}]).Match(n).Ambiguous);
    }

    [Fact]
    public async Task OnlyMatchingActiveInvoiceCanReceiveMissingAttachments()
    {
        var invoice = Input();
        var entry = await register.Import(invoice,"operator","XML",default);
        await sync.Run(null,default);
        var folder = Assert.Single(await documents.Folders("operator",null,entry.Id,default));
        Assert.Equal("TESTE",folder.Supplier);
        Assert.Equal(invoice.Key,folder.Key);
        var data = "%PDF-%%EOF"u8.ToArray();
        var prior = new byte[2024];
        data.CopyTo(prior,0);
        Assert.False(await documents.Upload("operator",Id,folder.Key,"Boleto 2849.pdf",prior,default));
        await Assert.ThrowsAsync<TrelloException>(()=>documents.Upload("operator",Id,folder.Key,"Boleto 2849.pdf",data,default));
        await Assert.ThrowsAsync<TrelloException>(()=>documents.Upload("operator",Id,"wrong","Nota.pdf",data,default));
        await Assert.ThrowsAsync<TrelloException>(()=>documents.Upload("operator",Id,folder.Key,"../nota.pdf",data,default));
        Assert.True(await documents.Upload("operator",Id,folder.Key,"Nota.pdf",data,default));
        transport.Away=true;
        await Assert.ThrowsAsync<TrelloException>(()=>documents.Upload("operator",Id,folder.Key,"Nota.pdf",data,default));
        // O cartão saiu da lista, mas continua aberto no quadro: criar outro é escolha da pessoa, com o aviso.
        var existing = await documents.Existing(folder.Key!,default);
        Assert.Equal(Id,existing.Card?.Id);
        Assert.Contains("Já existe um cartão",existing.Notices[0]);
        Assert.Equal(1,transport.Uploads);
    }

    [Fact]
    public async Task CardChosenInCaptureReplacesTheLinkOnlyOfTheCardItCameFrom()
    {
        var invoice = Input();
        await register.Import(invoice,"operator","XML",default);
        await sync.Run(null,default);
        var record = "card-"+SigningStore.Id(invoice.Key!,true);
        object Card(string? replaces) => new { DocumentId = (string?)null, BoardId = Board, Card = new TrelloCardLink(NewId,"https://trello.com/c/efgh5678"), Rejected = false, Replaces = replaces };
        async Task<Danfe> Note() { await using var context = db.CreateDbContext(); return await context.Danfes.Include(n=>n.Events).SingleAsync(); }
        vault.Write(record,Card(null));
        await register.Refresh(invoice.Key!,null,default);
        Assert.Equal(Id,(await Note()).TrelloId);
        vault.Write(record,Card(Id));
        await register.Refresh(invoice.Key!,null,default);
        var note = await Note();
        Assert.Equal((NewId,"https://trello.com/c/efgh5678"),(note.TrelloId,note.TrelloUrl));
        Assert.Null(note.TrelloStage);
        Assert.Contains(note.Events,e=>e.Kind=="Vínculo refeito");
    }

    [Fact]
    public async Task SignedVersionReplacesUnsignedAndOlderAttachments()
    {
        var entry = await register.Import(Input(),"operator","XML",default);
        await sync.Run(null,default);
        var key = Assert.Single(await documents.Folders("operator",null,entry.Id,default)).Key!;
        object Upload(string id, string name) => new { id, name, isUpload = true, bytes = 10, mimeType = "application/pdf" };
        const string current = "TESTE 2849 - ASSINADA fedcba9876543210.pdf";
        transport.Attachments = [Upload("c00000000000000000000001","TESTE 2849.pdf"),
            Upload("c00000000000000000000002","TESTE 2849 - ASSINADA 0123456789abcdef.pdf"),
            Upload("c00000000000000000000003",current), Upload("c00000000000000000000004","Boleto 2849.pdf"),
            Upload("c00000000000000000000005","TESTE 2849 - COTAÇÃO.pdf")];

        var result = await documents.Replace("operator",Id,key,current,default);
        Assert.Equal(new[] {"TESTE 2849.pdf","TESTE 2849 - ASSINADA 0123456789abcdef.pdf"},result.Removed);
        Assert.Empty(result.Kept);
        Assert.Equal(new[] {"c00000000000000000000001","c00000000000000000000002"},transport.Deleted);

        // Token sem permissão de escrita: nada é removido e o resumo informa os anexos mantidos.
        transport.Deleted.Clear();
        transport.DeleteStatus = HttpStatusCode.Forbidden;
        var kept = await documents.Replace("operator",Id,key,current,default);
        Assert.Empty(kept.Removed);
        Assert.Equal(2,kept.Kept.Length);
        Assert.Empty(transport.Deleted);

        Assert.Equal(400,(await Assert.ThrowsAsync<TrelloException>(()=>documents.Replace("operator",Id,key,"TESTE 2849.pdf",default))).Status);
        Assert.Equal(400,(await Assert.ThrowsAsync<TrelloException>(()=>documents.Replace("operator",Id,key,"OUTRA 1111 - ASSINADA fedcba9876543210.pdf",default))).Status);
        Assert.Equal(409,(await Assert.ThrowsAsync<TrelloException>(()=>documents.Replace("operator",Id,key,"TESTE 2849 - COTAÇÃO - ASSINADA 0000000000000000.pdf",default))).Status);
        Assert.Equal(409,(await Assert.ThrowsAsync<TrelloException>(()=>documents.Replace("operator",Id,"wrong",current,default))).Status);
    }

    [Fact]
    public async Task CardLabelsBecomeOneCorrectionLetterInsteadOfTheXmlIssues()
    {
        transport.Labels=["Urgente","SEM  COTAÇÃO","Sem contrato de gestão"];
        var entry=await register.Import(Input(),"operator","XML",default);
        await sync.Run(null,default);
        var row=Assert.Single((await Query()).Rows);
        Assert.Contains(InvoiceRules.Correction,row.Issues);
        Assert.DoesNotContain("Contrato",row.Issues);
        Assert.DoesNotContain("Número da cotação",row.Issues);
        Assert.Contains(row.Problems,p=>p.Label=="Carta de correção: sem cotação e sem contrato de gestão" && !p.Unverified);
        Assert.Equal(1,(await Query(new() { Metric="correction" })).Count);

        // Uma edição no Fiora não relê o cartão: as etiquetas da última leitura continuam valendo.
        var detail=await register.Detail(entry.Id,default);
        await register.Review(entry.Id,new(detail.Revision,"Modalidade","Pix","conferido",clock.Today,null,null),"operator",default);
        row=Assert.Single((await Query()).Rows);
        Assert.Contains(InvoiceRules.Correction,row.Issues);
        Assert.DoesNotContain("Contrato",row.Issues);

        // A etiqueta sai quando a carta chega. O XML segue sem o contrato, e a pendência não volta por isso.
        transport.Labels=["SEM COTAÇÃO"];
        await sync.Run(null,default);
        row=Assert.Single((await Query()).Rows);
        Assert.Contains(row.Problems,p=>p.Label=="Carta de correção: sem cotação");
        Assert.DoesNotContain("Contrato",row.Issues);
        transport.Labels=[];
        await sync.Run(null,default);
        await sync.Run(null,default);
        row=Assert.Single((await Query()).Rows);
        Assert.DoesNotContain(InvoiceRules.Correction,row.Issues);
        Assert.DoesNotContain("Contrato",row.Issues);
        Assert.DoesNotContain("Número da cotação",row.Issues);
        Assert.Equal(0,(await Query(new() { Metric="correction" })).Count);

        transport.Labels=["SEM CONTRATO DE GESTÃO"];
        await sync.Run(null,default);
        Assert.Contains(InvoiceRules.Correction,Assert.Single((await Query()).Rows).Issues);
    }

    [Fact]
    public async Task CorrectionLetterRegisteredByHandStaysResolvedWhileTheLabelIsOnTheCard()
    {
        transport.Labels=["SEM CONTRATO DE GESTÃO"];
        var entry=await register.Import(Input(),"operator","XML",default);
        await sync.Run(null,default);
        var detail=await register.Detail(entry.Id,default);
        await register.Review(entry.Id,new(detail.Revision,"Carta de correção",InvoiceRules.Correction,"CC-e 1",clock.Today,null,null),"operator",default);
        foreach (var _ in new[] { 1,2 })
        {
            var row=Assert.Single((await Query()).Rows);
            Assert.DoesNotContain(InvoiceRules.Correction,row.Issues);
            Assert.DoesNotContain("Contrato",row.Issues);
            await sync.Run(null,default);
        }
    }

    [Fact]
    public async Task UncheckedItemsBeyondTheDocumentsAreOnePendingIssue()
    {
        transport.Items=["Conferência física","Boleto"];
        await register.Import(Input(),"operator","XML",default);
        await sync.Run(null,default);
        var row=Assert.Single((await Query()).Rows);
        Assert.Contains(row.Problems,p=>p.Label=="Falta no checklist: Conferência física");
        Assert.Contains("NF assinada",row.Issues);
        Assert.Equal(1,(await Query(new() { Metric="checklist" })).Count);
        transport.Checked=true;
        await sync.Run(null,default);
        Assert.DoesNotContain(InvoiceRules.Checklist,Assert.Single((await Query()).Rows).Issues);
    }

    [Theory]
    [InlineData("Entrada no Sistema", true)]
    [InlineData("Conferência física, ENTRADA NO SOUL MV", true)]
    [InlineData("Conferência física, Ateste", false)]
    public void EntryPendencyIsReadFromTheChecklistItemName(string evidence, bool expected) => Assert.Equal(expected, InvoiceRules.AwaitsEntry(evidence));

    [Fact]
    public async Task ProductsAwaitEntryOnlyWhileTheirInvoiceIsListedWithTheItemUnchecked()
    {
        var products=new InvoiceProducts(db,TimeProvider.System);
        transport.Items=["Conferência física"];
        var entry=await register.Import(Input(),"operator","XML",default);
        await using (var seed=db.CreateDbContext())
        {
            seed.Items.AddRange(new Item { Id=1,Code="000010",Name="SONDA DE TESTE (M)",Unit="UN" },new Item { Id=2,Code="000011",Name="SONDA DE TESTE FABRICANTE A",Unit="UN" });
            seed.ItemFamilyLinks.Add(new() { ItemId=2,MasterItemId=1,Status=FamilyLinkStatus.Confirmed,DecidedBy="teste" });
            // O mesmo produto por duas SCs na mesma nota.
            seed.AddRange(new InvoiceProduct { DanfeId=entry.Id,ItemId=2,Quantity=50,ReceivedOn=clock.Today.AddDays(-2),OrderNumber="77",CreatedBy="teste" },
                new InvoiceProduct { DanfeId=entry.Id,ItemId=2,Quantity=30.5m,ReceivedOn=clock.Today.AddDays(-1),OrderNumber="78",CreatedBy="teste" });
            await seed.SaveChangesAsync();
        }
        // Outra pendência do checklist não conta, nem a nota que ainda não foi lida do Trello.
        Assert.Empty((await products.AwaitingEntryAsync(default)).Rows);
        await sync.Run(null,default);
        Assert.Empty((await products.AwaitingEntryAsync(default)).Rows);

        transport.Items=["Conferência física","Entrada no Sistema"];
        await sync.Run(null,default);
        var list=await products.AwaitingEntryAsync(default);
        var row=Assert.Single(list.Rows);
        // O mestre liga à lista de críticos; código e nome são do produto que veio na nota.
        Assert.Equal((1,"000011","2849","TESTE",80.5m,clock.Today.AddDays(-1)),(row.ItemId,row.Code,row.Invoice,row.Supplier,row.Quantity,row.ReceivedOn));
        Assert.NotNull(list.ReadAt);

        transport.Checked=true;
        await sync.Run(null,default);
        Assert.Empty((await products.AwaitingEntryAsync(default)).Rows);
        transport.Checked=false;
        await sync.Run(null,default);
        Assert.Single((await products.AwaitingEntryAsync(default)).Rows);
        // Cartão fora da lista de origem: a nota sai do acompanhamento.
        transport.Away=transport.Other=true;
        await sync.Run(null,default);
        Assert.Empty((await products.AwaitingEntryAsync(default)).Rows);
    }

    [Fact]
    public async Task CheckedItemsDisappearAndCanReopenWithoutShowingAuditEvents()
    {
        var entry=await register.Import(Input(),"operator","XML",default);
        await sync.Run(null,default);
        transport.Checked = true;
        await sync.Run(null,default);
        var detail=await register.Detail(entry.Id,default,includeHistory:false);
        Assert.Empty(detail.Events);
        Assert.DoesNotContain(detail.Issues,i=>i.Kind=="NF assinada" || i.State==InvoiceRules.Closed);
        Assert.DoesNotContain("NF assinada",Assert.Single((await Query()).Rows).Issues);
        transport.Checked=false;
        await sync.Run(null,default);
        Assert.Contains("NF assinada",Assert.Single((await Query()).Rows).Issues);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CardOutOfTheSourceListLeavesThePanelAsPaidAndReturnReopens(bool archived)
    {
        // O painel é uma cópia da lista de origem: cartão movido ou arquivado tira a nota da tela como paga.
        transport.Other=true;
        var entry=await register.Import(Input(),"operator","XML",default);
        await sync.Run(null,default);
        Assert.Contains("NF assinada", (await Query()).Rows.Single(r=>r.Number=="2849").Issues);
        if (archived) transport.Archived=true; else transport.Away=true;
        var result=await sync.Run(null,default);
        Assert.Equal(0,result.Failed);
        Assert.Equal("1 nota saiu da lista de origem e foi dada como paga.",result.Message);
        Assert.DoesNotContain((await Query()).Rows,r=>r.Number=="2849");
        Assert.Equal("2849",Assert.Single((await Query(new() { Operation=TrelloFlow.Paid })).Rows).Number);
        var paid=await register.Detail(entry.Id,default);
        Assert.Equal(clock.Today,paid.Paid);
        Assert.Null(paid.Error);
        Assert.Single(paid.Events,e=>e.Kind=="Encaminhamento");
        Assert.Single(paid.Events,e=>e.Kind==TrelloFlow.Paid);
        // Sincronizar de novo não repete a baixa.
        await sync.Run(null,default);
        Assert.Single((await register.Detail(entry.Id,default)).Events,e=>e.Kind==TrelloFlow.Paid);

        transport.Archived=transport.Away=false;
        transport.Returned=true;
        await sync.Run(null,default);
        var restored=await register.Detail(entry.Id,default);
        Assert.Null(restored.Paid);
        Assert.Single(restored.Events,e=>e.Kind=="Reabertura");
        Assert.Equal(TrelloFlow.Returned,(await Query()).Rows.Single(r=>r.Number=="2849").Operation);
    }

    [Theory]
    [InlineData("Pagamento")][InlineData("Pagamento de parcela")][InlineData("Encaminhamento")][InlineData("Devolução")]
    public async Task CannotOverrideTrelloByHand(string action)
    {
        var item=await register.Import(Input(),"operator","XML",default);
        await Assert.ThrowsAsync<TrackingException>(()=>register.Review(item.Id,
            new(1,action,null,"conferência",clock.Today,1,null),"admin",default));
    }

    [Fact]
    public async Task ExistingCardsWithoutInvoiceAppearAndXmlCompletesTheSameRecord()
    {
        var result=await sync.Run(null,default);
        Assert.Equal(1,result.Updated);
        var row=Assert.Single((await Query()).Rows);
        Assert.Equal("2849",row.Number);
        Assert.Equal("TESTE",row.Supplier);
        Assert.Null(row.Total);
        var adopted=await register.Detail(row.Id,default);
        Assert.Equal(CardAdoption.Origin,adopted.Origin);
        Assert.Equal(Id,adopted.CardId);
        Assert.Equal(TrelloFlow.InList,adopted.Stage);
        Assert.Contains(adopted.Issues,i=>i.Kind=="Identificação");
        await sync.Run(null,default);
        Assert.Single((await Query()).Rows);

        var imported=await register.Import(Input(),"operator","XML",default);
        Assert.Equal(row.Id,imported.Id);
        var complete=await register.Detail(row.Id,default);
        Assert.Equal(100,complete.Total);
        Assert.Equal("12345678000195",complete.Cnpj);
        Assert.Equal(Id,complete.CardId);
        Assert.DoesNotContain(complete.Issues,i=>i.Kind=="Identificação" && i.State!=InvoiceRules.Closed);
        await sync.Run(null,default);
        Assert.Equal(100,Assert.Single((await Query()).Rows).Total);
    }

    [Theory]
    [InlineData("NF 123 - ACME LTDA - 1234567 - VENCIMENTO 10/01/2027","","123","ACME LTDA","1234567")]
    [InlineData("NF 0456 - Fornecedor Exemplo - COTAÇÃO PENDENTE - VALIDADE PENDENTE","","456","Fornecedor Exemplo",null)]
    [InlineData("Pagamento","Fornecedor: Beta SA\nNF-e 77 · Série 2\nTotal: R$ 1.234,50","77","Beta SA",null)]
    public void ReadsBoardTitlesAndFioraDescriptions(string title,string description,string number,string supplier,string? quote)
    {
        var data=CardAdoption.Read(new(Id,title,description,Source,"",false,[]));
        Assert.NotNull(data);
        Assert.Equal(number,data.Number);
        Assert.Equal(supplier,data.Supplier);
        Assert.Equal(quote,data.Quote);
        if (description.Contains("Total")) Assert.Equal(1234.50m,data.Total);
    }

    [Fact]
    public async Task FolderXmlCompletesOnlyTheCardOwnRecord()
    {
        await sync.Run(null,default);
        var pending=Assert.Single(await documents.Folders("operator",null,null,default));
        Assert.Null(pending.Key);
        Assert.Equal("TESTE",pending.Supplier);
        Assert.Equal("2849",pending.Number);
        var data=new byte[2024];
        await Assert.ThrowsAsync<TrelloException>(()=>documents.Upload("operator",Id,"x","Nota.pdf",data,default));

        var other=await Assert.ThrowsAsync<TrackingException>(()=>register.Import(Input() with {Number="2850"},"operator","Pasta da nota",default,Id));
        Assert.Equal(409,other.Status);
        await Assert.ThrowsAsync<TrackingException>(()=>register.Import(Input(),"operator","Pasta da nota",default,"100000000000000000000009"));

        var row=Assert.Single((await Query()).Rows);
        Assert.Equal(row.Id,(await register.Import(Input(),"operator","Pasta da nota",default,Id)).Id);
        var folder=Assert.Single(await documents.Folders("operator",null,null,default));
        Assert.Equal(Input().Key,folder.Key);
        var detail=await register.Detail(row.Id,default);
        Assert.Equal(100,detail.Total);
        Assert.NotNull(detail.Facts);
    }

    [Fact]
    public async Task CardsOfDifferentSuppliersShareTheSameQuotation()
    {
        await using (var context=db.CreateDbContext())
        {
            context.Quotations.Add(new() { QuotationNumber="7654321" });
            await context.SaveChangesAsync();
        }
        TrackingCard Card(string id,string title)=>new(id,title,"",Source,"",false,[]);
        await using (var context=db.CreateDbContext())
            Assert.Equal(0,await CardAdoption.Adopt(context,[
                Card("200000000000000000000001","NF 10 - ALFA LTDA - 1234567 - VENCIMENTO 10/01/2027"),
                Card("200000000000000000000002","NF 11 - BETA SA - 1234567 - VENCIMENTO 10/01/2027"),
                Card("200000000000000000000003","NF 12 - GAMA ME - 7654321"),
                Card("200000000000000000000003","NF 12 - GAMA ME - 7654321")],clock,default));
        await using var check=db.CreateDbContext();
        Assert.Equal(3,await check.Danfes.CountAsync());
        Assert.Single(await check.Quotations.Where(q=>q.QuotationNumber=="1234567").ToListAsync());
        Assert.Single(await check.Quotations.Where(q=>q.QuotationNumber=="7654321").ToListAsync());
        Assert.Equal(2,await check.Danfes.CountAsync(n=>n.Quotation!.QuotationNumber=="1234567"));
    }

    [Theory]
    [InlineData("Reunião de fechamento","")]
    [InlineData("NF 12 e NF 13 - ACME","")]
    [InlineData("NF 12","")]
    public void CardsWithoutSingleInvoiceAndSupplierAreLeftOut(string title,string description) =>
        Assert.Null(CardAdoption.Read(new(Id,title,description,Source,"",false,[])));

    public void Dispose()=>Directory.Delete(dir,true);
}
