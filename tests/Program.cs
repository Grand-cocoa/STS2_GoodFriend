using GoodFriend;

int checks = 0;
void Expect(bool actual, string scenario)
{
    if (!actual) throw new InvalidOperationException(scenario);
    checks++;
}

var host = new Seat(7);
var guest = new Seat(9);
Seat[] duo = [host, guest];
int NoRoll(int _) => throw new InvalidOperationException("没有接手者或只有一人可接时不应消耗战斗随机数");
Expect(HotPotRules.IsManualPlay(false, true), "手动打出一张牌触发传锅");
Expect(!HotPotRules.IsManualPlay(false, false), "手打牌的额外重复不再传锅");
Expect(!HotPotRules.IsManualPlay(true, true) && !HotPotRules.IsManualPlay(true, false), "自动打牌及其重复均不传锅");
Expect(HotPotRules.ChooseRecipient(host, [host], p => p.Id, NoRoll) == null, "无人可接时原持有人和次数不变");
Expect(HotPotRules.ChooseRecipient(host, duo, p => p.Id, NoRoll) == guest, "双人局交给唯一存活的队友");
foreach (bool upgraded in new[] { false, true })
{
    Expect(HotPotRules.Damage(0, upgraded) == (5, 4), "普通及升级锅初始均为自伤 5、群伤 4");
    Expect(HotPotRules.Damage(1, upgraded) == (upgraded ? (6, 7) : (7, 8)), "成功转手一次的伤害");
    Expect(HotPotRules.Damage(4, upgraded) == (upgraded ? (9, 16) : (13, 20)), "四次转手的伤害");
    Expect(HotPotRules.Damage(100, upgraded) == (upgraded ? (105, 304) : (205, 404)), "同回合可反复传递");
}

Seat[] partyOrder = [guest, new(1), host, new(3)];
Seat[] expectedRecipients = [partyOrder[1], partyOrder[3], guest];
for (int roll = 0; roll < expectedRecipients.Length; roll++)
{
    int Pick(int count)
    {
        Expect(count == 3, "四人局每次有三名其他玩家可接锅");
        return roll;
    }
    var firstClient = HotPotRules.ChooseRecipient(host, partyOrder, p => p.Id, Pick);
    var secondClient = HotPotRules.ChooseRecipient(host, partyOrder.Reverse(), p => p.Id, Pick);
    Expect(firstClient == expectedRecipients[roll] && firstClient == secondClient, "两端座位顺序不同也会选中同一位队友");
}

var echo = new EchoTurn<PlayedType>();
Expect(!echo.RecordFirst(true, PlayedType.Attack) && !echo.RecordFirst(false, PlayedType.Attack), "新搭档从下回合起生效");
foreach (bool firstIsIssuer in new[] { true, false })
{
    echo.Begin();
    Expect(!echo.RecordFirst(firstIsIssuer, PlayedType.Attack), "先出牌的人需要等搭档的首牌");
    Expect(!echo.RecordFirst(firstIsIssuer, PlayedType.Skill), "第二张牌不会覆盖自己已出的首牌");
    Expect(echo.RecordFirst(!firstIsIssuer, PlayedType.Attack), "无论谁先出，两人首牌同类型就触发");
    Expect(!echo.RecordFirst(!firstIsIssuer, PlayedType.Attack), "同一对搭档每回合只触发一次");
}
echo.Begin();
echo.RecordFirst(false, PlayedType.Power);
Expect(!echo.RecordFirst(true, PlayedType.Skill) && !echo.RecordFirst(true, PlayedType.Power), "两张首牌不同类型时本回合不再重试");

var claims = new InsuranceClaims<string>();
string[] party = ["Ironclad", "Silent", "Regent", "Defect"];
Expect(!claims.CoversWipe(party, _ => true), "An uninsured wipe ends the run");
Expect(!claims.File("Ironclad", true, true), "A prevented death does not cash a policy");
Expect(!claims.File("Defect", false, false), "An uninsured player cannot file");
Expect(claims.File("Silent", true, false), "Covered death before the last member falls");
Expect(!claims.File("Silent", true, false), "A stacked policy pays only one claim");
Expect(!claims.CoversWipe(party, p => p != "Regent"), "One living player keeps the usual turn order");
Expect(claims.CoversWipe(party, _ => true), "An earlier pending claim rescues an uninsured last death");
Expect(claims.File("Regent", true, false), "A second insured player can die in the same attack");
Expect(claims.Redeem("Silent") && claims.Contains("Regent"), "Pay each covered player independently");
Expect(claims.Redeem("Regent") && !claims.Redeem("Silent"), "A claim pays at most once");
Expect(!claims.CoversWipe(party, _ => true), "Spent policies cannot rescue a second wipe");

var scrap = new ScrapClaims<string, string>();
scrap.Mark("Silent", ["wound-1", "wound-2", "wound-3", "wound-4", "dazed"]);
scrap.Mark("Defect", ["wound-1", "dazed"]);
scrap.Exhaust("wound-2", false);
foreach (string card in new[] { "wound-1", "wound-3", "wound-4", "dazed" }) scrap.Exhaust(card, true);
scrap.Exhaust("dazed", true);
scrap.Exhaust("newly-drawn-wound", true);
var payout = scrap.Settle().ToDictionary();
Expect(payout["Silent"] == 12, "Only the four marked cards exhausted by Ethereal pay out");
Expect(payout["Defect"] == 6, "Another collector is paid for their own snapshot");
Expect(scrap.Settle().Length == 0, "The next turn cannot pay claims twice");
scrap.Exhaust("wound-2", true);
Expect(scrap.Settle().Length == 0, "Unspent marks expire at the end of that turn");

Console.WriteLine($"{checks} battle rule checks passed.");

sealed record Seat(ulong Id);
enum PlayedType { Attack, Skill, Power }
