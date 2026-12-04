using System.Text;
using Tms.Modules.Finance.Application;
using Tms.Modules.Finance.Core;
using Tms.Modules.Parties.Core;
using Tms.Shared.Abstractions.Exceptions;

namespace Tms.UnitTests;

public class TreasuryTests
{
    private const string Camt = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Document xmlns="urn:iso:std:iso:20022:tech:xsd:camt.053.001.02">
          <BkToCstmrStmt>
            <GrpHdr><MsgId>MSG1</MsgId><CreDtTm>2026-11-17T08:00:00</CreDtTm></GrpHdr>
            <Stmt>
              <Id>STMT-214</Id><ElctrncSeqNb>214</ElctrncSeqNb><CreDtTm>2026-11-17T08:00:00</CreDtTm>
              <Acct><Id><Othr><Id>160-0000000012345-67</Id></Othr></Id><Ccy>RSD</Ccy></Acct>
              <Bal><Tp><CdOrPrtry><Cd>OPBD</Cd></CdOrPrtry></Tp><Amt Ccy="RSD">1000.00</Amt><CdtDbtInd>CRDT</CdtDbtInd></Bal>
              <Bal><Tp><CdOrPrtry><Cd>CLBD</Cd></CdOrPrtry></Tp><Amt Ccy="RSD">95380.00</Amt><CdtDbtInd>CRDT</CdtDbtInd></Bal>
              <Ntry>
                <Amt Ccy="RSD">96500.00</Amt><CdtDbtInd>CRDT</CdtDbtInd><BookgDt><Dt>2026-11-15</Dt></BookgDt><AcctSvcrRef>REF-1</AcctSvcrRef>
                <NtryDtls><TxDtls><RltdPties><Dbtr><Nm>Šumadija Pak d.o.o.</Nm></Dbtr><DbtrAcct><Id><Othr><Id>170-33344-55</Id></Othr></Id></DbtrAcct></RltdPties>
                <RmtInf><Strd><CdtrRefInf><Ref>97 0412-26</Ref></CdtrRefInf></Strd></RmtInf></TxDtls></NtryDtls>
              </Ntry>
              <Ntry>
                <Amt Ccy="RSD">2120.00</Amt><CdtDbtInd>DBIT</CdtDbtInd><BookgDt><Dt>2026-11-16</Dt></BookgDt>
                <NtryDtls><TxDtls><RltdPties><Cdtr><Nm>Telekom Srbija</Nm></Cdtr></RltdPties><RmtInf><Ustrd>račun 11/2026</Ustrd></RmtInf></TxDtls></NtryDtls>
              </Ntry>
            </Stmt>
          </BkToCstmrStmt>
        </Document>
        """;

    [Fact]
    public void Camt053_is_parsed_with_signs_parties_references_and_balances()
    {
        var s = StatementParser.Parse(Encoding.UTF8.GetBytes(Camt), null, "izvod.xml");
        Assert.Equal("214", s.Number);
        Assert.Equal(new DateOnly(2026, 11, 17), s.Date);
        Assert.Equal(95380.00m, s.ClosingBalance);
        Assert.Equal(2, s.Lines.Count);
        Assert.Equal(96500m, s.Lines[0].Amount);
        Assert.Equal("Šumadija Pak d.o.o.", s.Lines[0].CounterpartyName);
        Assert.Equal("97 0412-26", s.Lines[0].Reference);
        Assert.Equal("REF-1", s.Lines[0].BankReference);
        Assert.Equal(-2120m, s.Lines[1].Amount);
        Assert.Equal("Telekom Srbija", s.Lines[1].CounterpartyName);
        Assert.Equal("račun 11/2026", s.Lines[1].Description);
    }

    [Fact]
    public void Csv_statement_accepts_semicolons_local_decimals_and_dates()
    {
        const string csv = "﻿date;counterparty;counterpartyAccount;reference;description;amount;currency\n" +
                           "17.11.2026;Beta Trade d.o.o.;RS35 325;97 F-2026-0101;uplata;\"1.480,00\";EUR\n" +
                           "2026-11-16;NIS a.d.;;zbirni;gorivo;-284120.40;EUR\n";
        var s = StatementParser.Parse(Encoding.UTF8.GetBytes(csv), "csv", "x.csv");
        Assert.Equal(2, s.Lines.Count);
        Assert.Equal(1480m, s.Lines[0].Amount);
        Assert.Equal(new DateOnly(2026, 11, 17), s.Lines[0].Date);
        Assert.Equal(-284120.40m, s.Lines[1].Amount);
        Assert.NotEqual(StatementParser.ExternalId(s.Lines[0]), StatementParser.ExternalId(s.Lines[1]));
    }

    [Fact]
    public void Csv_statement_rejects_a_bad_row_with_its_number()
    {
        var ex = Assert.Throws<ValidationException>(() => StatementParser.Parse(Encoding.UTF8.GetBytes("date,amount\nnope,1\n"), "csv", null));
        Assert.Equal("csv_invalid_value", ex.Code);
        Assert.Equal("2", ex.Params["row"]);
    }

    [Theory]
    [InlineData("1234.56", 1234.56)]
    [InlineData("-1.234,56", -1234.56)]
    [InlineData("1 234,5", 1234.5)]
    [InlineData("1,234.56", 1234.56)]
    public void Csv_decimals(string input, double expected) => Assert.Equal((decimal)expected, Csv.Decimal(input));

    [Fact]
    public void Payroll_line_total_is_base_plus_per_diem_in_rsd_plus_overtime_minus_deductions()
    {
        var l = new PayrollLine { BasePay = 98000m, DaysAbroad = 14, Overtime = 6200m, Deductions = 12000m };
        l.Recompute(45m, 117.152m);
        Assert.Equal(630m, l.PerDiemEur);
        Assert.Equal(73805.76m, l.PerDiemRsd);
        Assert.Equal(98000m + 73805.76m + 6200m - 12000m, l.Total);
    }

    [Fact]
    public void Deadlines_vat_june_next_year_excise_end_of_following_month()
    {
        Assert.Equal(new DateOnly(2027, 6, 30), VatRefundService.DeadlineFor(new DateOnly(2026, 9, 30)));
        Assert.Equal(new DateOnly(2027, 1, 31), ExciseService.DeadlineFor(2026, 4));
        Assert.Equal(new DateOnly(2026, 10, 31), ExciseService.DeadlineFor(2026, 3));
        Assert.Equal((new DateOnly(2026, 4, 1), new DateOnly(2026, 6, 30)), ExciseService.Range(2026, 2));
        Assert.Throws<ValidationException>(() => ExciseService.Range(2026, 5));
    }

    [Fact]
    public void Partner_document_status_by_validity()
    {
        var today = new DateOnly(2026, 12, 1);
        Assert.Equal("expired", Partners.DocumentStatus(new DateOnly(2026, 10, 31), today));
        Assert.Equal("expiring", Partners.DocumentStatus(new DateOnly(2026, 12, 10), today));
        Assert.Equal("valid", Partners.DocumentStatus(new DateOnly(2027, 3, 31), today));
        Assert.Equal("blocked", Partners.StatusOf(new Party { IsBlocked = true }));
        Assert.Equal("pendingCheck", Partners.StatusOf(new Party { CarrierStatus = "pendingCheck" }));
    }
}
