using System.Xml.Linq;
using NUnit.Framework;
using s2industries.ZUGFeRD;
using Shouldly;

namespace Csv2Zugferd.Tests;

[TestFixture]
public class InvoiceExporterTests
{
    private InvoiceDescriptor _desc = null!;
    private Models.ZugferdConfig _zugferdConfig = null!;
    private string _tempDir = null!;

    [SetUp]
    public void SetUp()
    {
        _desc = TestHelper.MapFromTestData("config_rows.yml", "test_rows.csv");
        _zugferdConfig = TestHelper.LoadTestConfig("config_rows.yml").Zugferd;
        _tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(_tempDir);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }

    [Test]
    public void SaveXml_CreatesFile()
    {
        var path = Path.Combine(_tempDir, "test.xml");

        InvoiceExporter.SaveXml(_desc, path, _zugferdConfig);

        File.Exists(path).ShouldBeTrue();
    }

    [Test]
    public void SaveXml_FileNotEmpty()
    {
        var path = Path.Combine(_tempDir, "test.xml");

        InvoiceExporter.SaveXml(_desc, path, _zugferdConfig);

        new FileInfo(path).Length.ShouldBeGreaterThan(0);
    }

    [Test]
    public void SaveXml_ValidXml()
    {
        var path = Path.Combine(_tempDir, "test.xml");
        InvoiceExporter.SaveXml(_desc, path, _zugferdConfig);

        Should.NotThrow(() => XDocument.Load(path));
    }

    [Test]
    public void SaveXml_ContainsBuyerId()
    {
        var path = Path.Combine(_tempDir, "test.xml");
        InvoiceExporter.SaveXml(_desc, path, _zugferdConfig);

        var content = File.ReadAllText(path);
        content.ShouldContain("<ram:ID>012345</ram:ID>");
    }

    [Test]
    public void SaveXml_ContainsSellerId()
    {
        var path = Path.Combine(_tempDir, "test.xml");
        InvoiceExporter.SaveXml(_desc, path, _zugferdConfig);

        var content = File.ReadAllText(path);
        content.ShouldContain("<ram:ID>1234567890</ram:ID>");
    }

    [Test]
    public void SaveXml_ContainsInvoiceNumber()
    {
        var path = Path.Combine(_tempDir, "test.xml");
        InvoiceExporter.SaveXml(_desc, path, _zugferdConfig);

        var content = File.ReadAllText(path);
        content.ShouldContain("471102");
    }

    [Test]
    public void SaveXml_ContainsTradeLineItems()
    {
        var path = Path.Combine(_tempDir, "test.xml");
        InvoiceExporter.SaveXml(_desc, path, _zugferdConfig);

        var content = File.ReadAllText(path);
        content.ShouldContain("IncludedSupplyChainTradeLineItem");
    }

    [Test]
    public void SaveXml_VersionAndProfile()
    {
        var path = Path.Combine(_tempDir, "test.xml");
        InvoiceExporter.SaveXml(_desc, path, _zugferdConfig);

        var content = File.ReadAllText(path);
        content.ShouldContain("urn:cen.eu:en16931:2017");
    }

    [Test]
    public void SaveXml_ContainsSellerBankAccount()
    {
        var path = Path.Combine(_tempDir, "test.xml");
        InvoiceExporter.SaveXml(_desc, path, _zugferdConfig);

        var content = File.ReadAllText(path);
        content.ShouldContain("SpecifiedTradeSettlementPaymentMeans");
        content.ShouldContain("<ram:TypeCode>58</ram:TypeCode>");
        content.ShouldContain("<ram:IBANID>DE02120300000000202051</ram:IBANID>");
        content.ShouldContain("<ram:PaymentReference>471102</ram:PaymentReference>");
    }

    [TestCase("Extended")]
    [TestCase("EN16931")]
    [TestCase("XRechnung")]
    public void SaveXml_DirectDebit(string profile)
    {
        var config = TestHelper.LoadTestConfig("config_directdebit.yml");
        config.Zugferd.Profile = profile;
        var rows = TestHelper.ReadTestCsv("test_directdebit.csv", config.Csv);
        var desc = InvoiceMapper.Map(rows, config);
        var path = Path.Combine(_tempDir, "dd.xml");

        InvoiceExporter.SaveXml(desc, path, config.Zugferd);

        var content = File.ReadAllText(path);
        content.ShouldContain("<ram:TypeCode>59</ram:TypeCode>");
        content.ShouldContain("<ram:CreditorReferenceID>DE98ZZZ09999999999</ram:CreditorReferenceID>");
        content.ShouldContain("<ram:DirectDebitMandateID>MANDAT-2013-001</ram:DirectDebitMandateID>");
        content.ShouldContain("<ram:IBANID>DE89370400440532013000</ram:IBANID>");
    }

    [TestCase("EN16931")]
    [TestCase("Extended")]
    [TestCase("XRechnung")]
    public void Export_TaxExempt_WritesExemptionReasonCode(string profile)
    {
        var config = TestHelper.LoadTestConfig("config_taxexempt.yml");
        config.Zugferd.Profile = profile;
        var rows = TestHelper.ReadTestCsv("test_taxexempt.csv", config.Csv);
        var desc = InvoiceMapper.Map(rows, config);
        var path = Path.Combine(_tempDir, "taxexempt.xml");

        InvoiceExporter.SaveXml(desc, path, config.Zugferd);

        var xml = XDocument.Load(path);
        var taxes = xml.Root!
            .Element(Rsm + "SupplyChainTradeTransaction")!
            .Element(Ram + "ApplicableHeaderTradeSettlement")!
            .Elements(Ram + "ApplicableTradeTax")
            .ToList();
        taxes.Count.ShouldBe(2);
        var export = taxes.Single(tax => tax.Element(Ram + "CategoryCode")!.Value == "G");
        export.Element(Ram + "ExemptionReasonCode")!.Value.ShouldBe("VATEX-EU-G");
        export.Element(Ram + "ExemptionReason")!.Value.ShouldBe("Ausfuhrlieferung");
        var standard = taxes.Single(tax => tax.Element(Ram + "CategoryCode")!.Value == "S");
        standard.Element(Ram + "ExemptionReasonCode").ShouldBeNull();
        standard.Element(Ram + "ExemptionReason").ShouldBeNull();
    }

    [Test]
    public void Export_CreditNote_WritesTypeCode381()
    {
        var config = TestHelper.LoadTestConfig("config_creditnote.yml");
        var rows = TestHelper.ReadTestCsv("test_creditnote.csv", config.Csv);
        var desc = InvoiceMapper.Map(rows, config);
        var path = Path.Combine(_tempDir, "creditnote.xml");

        InvoiceExporter.SaveXml(desc, path, config.Zugferd);

        var xml = XDocument.Load(path);
        xml.Root!.Element(Rsm + "ExchangedDocument")!.Element(Ram + "TypeCode")!.Value.ShouldBe("381");
    }

    [Test]
    public void Export_PrecedingInvoice_WritesInvoiceReferencedDocument()
    {
        var config = TestHelper.LoadTestConfig("config_creditnote.yml");
        var rows = TestHelper.ReadTestCsv("test_creditnote.csv", config.Csv);
        var desc = InvoiceMapper.Map(rows, config);
        var path = Path.Combine(_tempDir, "creditnote.xml");

        InvoiceExporter.SaveXml(desc, path, config.Zugferd);

        var xml = XDocument.Load(path);
        XNamespace qdt = "urn:un:unece:uncefact:data:standard:QualifiedDataType:100";
        var reference = xml.Descendants(Ram + "ApplicableHeaderTradeSettlement").Elements(Ram + "InvoiceReferencedDocument").Single();
        reference.Element(Ram + "IssuerAssignedID")!.Value.ShouldBe("471102");
        var dateTimeString = reference.Element(Ram + "FormattedIssueDateTime")!.Element(qdt + "DateTimeString")!;
        dateTimeString.Value.ShouldBe("20130605");
        dateTimeString.Attribute("format")!.Value.ShouldBe("102");
    }

    [Test]
    public void Export_LineAllowance_WritesSpecifiedTradeAllowanceChargeAndNetLineTotal()
    {
        var path = Path.Combine(_tempDir, "allowance.xml");
        InvoiceExporter.SaveXml(_desc, path, _zugferdConfig);

        var xml = XDocument.Load(path);
        var firstItem = xml.Descendants(Ram + "IncludedSupplyChainTradeLineItem").First();
        var allowance = firstItem.Descendants(Ram + "SpecifiedLineTradeSettlement").Elements(Ram + "SpecifiedTradeAllowanceCharge").Single();

        allowance.Descendants(Udt + "Indicator").Single().Value.ShouldBe("false");
        allowance.Element(Ram + "ActualAmount")!.Value.ShouldBe("17.94");
        firstItem.Descendants(Ram + "LineTotalAmount").Single().Value.ShouldBe("71.76");
        // Kein Brutto-Preisblock ohne ChargeAmount (Schemafehler)
        firstItem.Descendants(Ram + "GrossPriceProductTradePrice").ShouldBeEmpty();
        xml.Descendants(Ram + "SpecifiedTradeSettlementHeaderMonetarySummation").Elements(Ram + "LineTotalAmount").Single().Value.ShouldBe("85.26");
        xml.Descendants(Ram + "SpecifiedTradeSettlementHeaderMonetarySummation").Elements(Ram + "AllowanceTotalAmount").Single().Value.ShouldBe("0.00");
    }

    [Test]
    public void Export_CreditNoteWithoutDelivery_WritesApplicableHeaderTradeDelivery()
    {
        var config = TestHelper.LoadTestConfig("config_creditnote.yml");
        var desc = TestHelper.MapFromTestData("config_creditnote.yml", "test_creditnote.csv");
        var path = Path.Combine(_tempDir, "creditnote.xml");

        InvoiceExporter.SaveXml(desc, path, config.Zugferd);

        var xml = XDocument.Load(path);
        var delivery = xml.Descendants(Ram + "ApplicableHeaderTradeDelivery").ShouldHaveSingleItem();
        delivery.Descendants(Udt + "DateTimeString").Single().Value.ShouldBe("20130612");
    }

    [Test]
    public void Export_LineTotalsSumEqualsHeaderLineTotalAmount()
    {
        var (config, rows) = TestHelper.CreateRoundingTestCase();
        var desc = InvoiceMapper.Map(rows, config);
        var path = Path.Combine(_tempDir, "rounding.xml");

        InvoiceExporter.SaveXml(desc, path, config.Zugferd);

        var xml = XDocument.Load(path);
        var lineTotals = xml.Descendants(Ram + "IncludedSupplyChainTradeLineItem")
            .Select(item => ParseAmount(item.Descendants(Ram + "LineTotalAmount").Single().Value))
            .ToList();
        var headerLineTotal = ParseAmount(
            xml.Descendants(Ram + "SpecifiedTradeSettlementHeaderMonetarySummation").Elements(Ram + "LineTotalAmount").Single().Value);
        var taxBasisAmounts = xml.Descendants(Ram + "ApplicableHeaderTradeSettlement").Elements(Ram + "ApplicableTradeTax")
            .Select(tax => tax.Element(Ram + "BasisAmount")!.Value)
            .ToList();

        lineTotals.Count.ShouldBe(8);
        lineTotals.Sum().ShouldBe(headerLineTotal);
        headerLineTotal.ShouldBe(394.83m);
        taxBasisAmounts.ShouldBe(["176.94", "217.89"], ignoreOrder: true);
    }

    private static readonly XNamespace Rsm = "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100";
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";
    private static readonly XNamespace Udt = "urn:un:unece:uncefact:data:standard:UnqualifiedDataType:100";

    private static decimal ParseAmount(string value) =>
        decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    [Test]
    [Ignore("Requires PDF template file")]
    public void SavePdfAsync_CreatesFile()
    {
        // Requires a real PDF template – skipped in automated runs
    }

    [Test]
    [Ignore("Requires PDF template file")]
    public void SavePdfAsync_FileNotEmpty()
    {
        // Requires a real PDF template – skipped in automated runs
    }
}
