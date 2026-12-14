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
    private const string XmlId = "c00000000000000000000001";
    private sealed class Transport : HttpMessageHandler
    {
        public bool Fail;
        public bool Ambiguous;
        public int Uploads;
        public bool Checked;
        public bool Away;
        public bool Archived;
        public bool Returned;
        public byte[]? Xml;
        public string Title = "NF 2849 - TESTE";
        public int Downloads;
        public HttpStatusCode? DirectFailure;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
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
            if (req.RequestUri!.AbsolutePath.StartsWith("/1/cards/"+Id+"/attachments/"+XmlId+"/download/"))
            {
                Downloads++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Xml!) });
            }
            var files = new[] { new { id = "a",name = "Boleto 2849.pdf",isUpload = true,bytes = (long)2024,mimeType = (string?)"application/pdf" } };
            if (Xml != null) files = [..files, new { id = XmlId, name = "arquivo da fornecedora", isUpload = true, bytes = (long)Xml.Length, mimeType = (string?)null }];
            object Card(string id) => new { id, name = Title, idBoard = Board, shortUrl = "https://trello.com/c/abcd1234",
                desc = "Fornecedor: TESTE\nNF-e 2849 · Série 1", idList = Away ? "end" : Source, closed = Archived, isTemplate = false,
                checklists = new[] { new { name = "Documentos",checkItems = new[] { new { id = "item",name = "NF assinada",state = Checked ? "complete" : "incomplete" } } } },
                attachments = files };
            object Move(int i, string from, string to) => new { id = "move"+i, date = DateTimeOffset.UtcNow.AddDays(-4+i),
                data = new { board = new { id = Board },card = new { id = Id },listBefore = new {id = from},listAfter = new {id = to} } };
            if (req.RequestUri!.AbsolutePath == "/1/cards/"+Id && DirectFailure.HasValue)
                return Task.FromResult(new HttpResponseMessage(DirectFailure.Value));
            object body = req.RequestUri!.AbsolutePath switch {
                "/1/boards/"+Board => new { id = Board,name = "Teste",shortLink = "aaaabbbb",closed = false,
                    lists = new[] { new { id = "end",name = "Destino",closed = false }, new {id = Source, name = "Origem", closed = false} },
                    members = Array.Empty<object>(), labels = Array.Empty<object>(), customFields = Array.Empty<object>() },
                "/1/cards/"+Id => Card(Id),
                "/1/lists/"+Source+"/cards" => Away ? Array.Empty<object>() : Ambiguous ? new[] { Card(Id),Card("100000000000000000000003") } : new[] { Card(Id) },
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
        documents = new(db,trello,new SigningStore(config,protection,new Env()),config);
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
        await Assert.ThrowsAsync<TrelloException>(()=>documents.Prior(folder.Key,default));
        Assert.Equal(1,transport.Uploads);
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

    [Fact]
    public async Task OnlyLossAfterAnalysisInfersPaymentAndReturnReopens()
    {
        var entry=await register.Import(Input(),"operator","XML",default);
        await sync.Run(null,default);
        Assert.Contains("NF assinada", Assert.Single((await Query()).Rows).Issues);
        transport.Away=true;
        transport.DirectFailure=HttpStatusCode.NotFound;
        Assert.Equal(1,(await sync.Run(null,default)).Failed);
        Assert.Null((await register.Detail(entry.Id,default)).Paid);
        transport.DirectFailure=null;
        await sync.Run(null,default);
        var away=Assert.Single((await Query()).Rows);
        Assert.Equal(TrelloFlow.Analysis,away.Operation);
        Assert.Empty(away.Issues);
        transport.Archived=true;
        Assert.Equal(1,(await sync.Run(null,default)).Failed);
        transport.Archived=false;
        transport.DirectFailure=HttpStatusCode.Unauthorized;
        Assert.Equal(1,(await sync.Run(null,default)).Failed);
        Assert.Null((await register.Detail(entry.Id,default)).Paid);
        transport.DirectFailure=HttpStatusCode.NotFound;
        await sync.Run(null,default);
        await sync.Run(null,default);
        Assert.Empty((await Query()).Rows);
        Assert.Single((await Query(new() { Operation=TrelloFlow.Paid })).Rows);
        Assert.Equal(clock.Today,(await register.Detail(entry.Id,default)).Paid);
        transport.Away=false;
        transport.Returned=true;
        await sync.Run(null,default);
        var restored=await register.Detail(entry.Id,default);
        Assert.Null(restored.Paid);
        Assert.Single(restored.Events,e=>e.Kind==TrelloFlow.Paid);
        Assert.Single(restored.Events,e=>e.Kind=="Reabertura");
        Assert.Equal(TrelloFlow.Returned,Assert.Single((await Query()).Rows).Operation);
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

    private byte[] NoteXml(string number = "2849")
    {
        var x = Input();
        var id = number == x.Number ? "NFe" + x.Key : "";
        var xml = "<nfeProc xmlns=\"http://www.portalfiscal.inf.br/nfe\"><NFe><infNFe Id=\"" + id + "\">" +
            $"<ide><nNF>{number}</nNF><serie>1</serie><dhEmi>{clock.Today:yyyy-MM-dd}T10:00:00-03:00</dhEmi></ide>" +
            $"<emit><CNPJ>{x.Cnpj}</CNPJ><xNome>TESTE COMERCIO LTDA</xNome></emit>" +
            "<total><ICMSTot><vNF>100.00</vNF></ICMSTot></total>" +
            $"<cobr><dup><dVenc>{clock.Today.AddDays(9):yyyy-MM-dd}</dVenc><vDup>100.00</vDup></dup></cobr>" +
            "<infAdic><infCpl>Contrato de gestão 45/2022</infCpl></infAdic></infNFe></NFe></nfeProc>";
        return System.Text.Encoding.UTF8.GetBytes(xml);
    }

    [Fact]
    public async Task XmlAttachedToCardRegistersTheNoteWhateverItsName()
    {
        transport.Title = "PAGAMENTO URGENTE - NF 2849 - TESTE - 1234567 - VENCIMENTO 23/12/2026 - conferir";
        transport.Xml = NoteXml();
        var result = await sync.Run(null,default);
        Assert.Equal(1,transport.Downloads);
        Assert.Contains("1 nota registrada pelo XML anexado ao cartão",result.Message);
        var row = Assert.Single((await Query()).Rows);
        Assert.Equal(100,row.Total);
        Assert.Equal("NF 2849 - TESTE - 1234567 - VENCIMENTO 23/12/2026",row.Title);
        var detail = await register.Detail(row.Id,default);
        Assert.Equal(Input().Key,detail.Key);
        Assert.Equal(Id,detail.CardId);
        Assert.Equal("Anexo do Trello",detail.Origin);
        Assert.Contains(detail.Parts,p => p.Due == clock.Today.AddDays(9));
        var folder = Assert.Single(await documents.Folders("operator",null,null,default));
        Assert.Equal("TESTE",folder.Supplier);
        await sync.Run(null,default);
        Assert.Equal(1,transport.Downloads);
    }

    [Fact]
    public async Task XmlOfAnotherNoteIsIgnored()
    {
        transport.Xml = NoteXml("2850");
        var result = await sync.Run(null,default);
        Assert.Equal(1,transport.Downloads);
        Assert.Null(Assert.Single((await Query()).Rows).Total);
        Assert.DoesNotContain("registrada",result.Message ?? "");
    }

    [Theory]
    [InlineData("Aprovação - NF 123 - ACME LTDA - 1234567 - VENCIMENTO 10/01/2027 - ok","NF 123 - ACME LTDA - 1234567 - VENCIMENTO 10/01/2027","123","ACME LTDA")]
    [InlineData("NF 77 - BETA SA - COTAÇÃO PENDENTE - VALIDADE PENDENTE","NF 77 - BETA SA - COTAÇÃO PENDENTE - VALIDADE PENDENTE","77","BETA SA")]
    [InlineData("Lembrete - NF-e 0045 - Gama ME","NF-e 0045 - Gama ME","45","Gama ME")]
    public void TitleRunsFromInvoiceToDueDate(string raw,string title,string number,string supplier)
    {
        Assert.Equal(title,CardAdoption.Title(raw));
        Assert.Equal((number,supplier),CardAdoption.TitleParts(raw));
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
