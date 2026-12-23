// 独立运行战斗、事件和商店规则回归测试，无需启动游戏。
using GoodFriend;

int checks = 0;
void Expect(bool actual, string scenario)
{
    if (!actual) throw new InvalidOperationException(scenario);
    checks++;
}

// 选择喝汤的人数和最后实际喝到的人数可能不同，洗碗工钱取前者。
Expect(!FriendRules.CanTakePot(1), "仅剩1点生命时不能端锅");
Expect(!FriendRules.CanTakePot(6), "恰好6点生命时不能端锅");
Expect(FriendRules.CanTakePot(7), "7点生命时允许端锅");
Expect(FriendRules.Meal(SoupChoice.Drink, 1, 0) == new SoupReward(Health: 12), "独自喝汤");
Expect(FriendRules.Meal(SoupChoice.Drink, 3, 0) == new SoupReward(Health: 3), "多人分汤");
Expect(FriendRules.Meal(SoupChoice.Drink, 1, 1) == default, "锅被端走时没有汤");
Expect(FriendRules.Meal(SoupChoice.Drink, 1, 2) == default, "争锅时汤洒了");
Expect(FriendRules.Meal(SoupChoice.Wash, 1, 1) == new SoupReward(Gold: 15), "有人选喝汤时洗碗得基础工钱");
Expect(FriendRules.Meal(SoupChoice.Wash, 0, 0) == new SoupReward(Gold: 30), "全员洗碗得双倍工钱");
Expect(FriendRules.Meal(SoupChoice.Take, 1, 1) == new SoupReward(GetsPot: true), "独自端走空锅");
Expect(FriendRules.Meal(SoupChoice.Take, 0, 3) == new SoupReward(Health: -6), "多人争锅各失去生命");
Expect(FriendRules.Meal(SoupChoice.Skipped, 0, 0) == default, "缺席玩家不参与结算");
// 藏宝图可以正常转交，但不能在失物招领中复制。普通牌仍按原规则处理。
foreach (bool isMap in new[] { false, true })
{
    Expect(FriendRules.ResolveLostItem(isMap, 0) == LostItemAction.Return, "无人认领时退回原件");
    Expect(FriendRules.ResolveLostItem(isMap, 1) == LostItemAction.Transfer, "一人认领时转交给认领人");
}
foreach (int count in new[] { 2, 3 })
{
    Expect(FriendRules.ResolveLostItem(true, count) == LostItemAction.Destroy, $"{count} 人认领同一张藏宝图时只销毁原件");
    Expect(FriendRules.ResolveLostItem(false, count) == LostItemAction.Copy, $"{count} 人认领同一张普通牌时照常发放复制品");
}

Expect(FriendRules.DiscountedPrice(10) == 0 && FriendRules.DiscountedPrice(25) == 0, "小票最多抵扣整笔售价");
Expect(FriendRules.DiscountedPrice(75) == 50, "删牌服务同样减免25金币");

// 失物招领只保存两组样式的编号。直接按旧存档和新存档的整数布局读回，防止升级时交换纹理和瑕疵。
{
    Expect(!AgedCardRules.TryGetWear(EventMark.None, out _, out _) &&
        !AgedCardRules.TryGetWear(EventMark.Recorded, out _, out _), "普通牌和仅被记录的牌不显示老旧");
    Expect(AgedCardRules.TryGetWear((EventMark)2, out int texture, out int defect) && texture == 0 && defect == 0,
        "旧复制品沿用基本老旧且没有额外瑕疵");
    Expect(AgedCardRules.Mark((EventMark)3, 12, 3, 1, "STRIKE") == (EventMark)3,
        "旧复制品再次标记不重抽、不丢合影标记");
    var combinations = new HashSet<(int, int)>();
    for (ulong seed = 0; seed < 256; seed++)
    {
        var marks = AgedCardRules.Mark(EventMark.Recorded, seed, 8, 1, "STRIKE");
        if (!AgedCardRules.TryGetWear(marks, out texture, out defect) ||
            (int)marks != (3 | texture << 2 | defect << 4))
            throw new InvalidOperationException("老旧样式和合影标记未按存档位保留");
        combinations.Add((texture, defect));
    }
    Expect(combinations.Count == 16, "纹理和印刷瑕疵的十六种组合均可生成");
    var seats = Enumerable.Range(0, 3).ToArray();
    EventMark Print(int slot) => AgedCardRules.Mark(EventMark.None, 278, 8, slot, "STRIKE");
    var firstClient = seats.ToDictionary(slot => slot, Print);
    Expect(firstClient.Values.Distinct().Count() > 1 && seats.Reverse().All(slot => firstClient[slot] == Print(slot)),
        "每个认领人独立确定样式，另一端按相反顺序生成仍逐人一致");
    Expect(AgedCardRules.Mark(Print(0), 23, 7, 2, "STRIKE") == Print(0), "再次标记同一张牌不改变原有样式");
    Expect(AgedCardRules.BaseCost(0, false, hasEmber: false) == 1 && AgedCardRules.BaseCost(1, false, hasEmber: false) == 2,
        "按当前等级计算，固定零费变一费，一费变两费");
    Expect(AgedCardRules.BaseCost(0, false, hasEmber: true) == 0, "余烬已将费用归零时，老旧不再加费");
    Expect(AgedCardRules.BaseCost(1, false, hasEmber: true) == 0, "重建后的基础费用非零时，余烬仍优先于老旧");
    Expect(AgedCardRules.BaseCost(0, true, hasEmber: false) == 0 && AgedCardRules.BaseCost(-1, false, hasEmber: false) == -1,
        "X费和无固定费用不加费");
}

// 甲、乙各持一张小票，丙不持票。成功交易才能发放或使用优惠。
{
    const ulong firstHolder = 7, secondHolder = 9, teammate = 12;
    var shop = new ReceiptDiscounts();
    shop.Complete(firstHolder, success: false, usedDiscount: false, hasReceipt: true);
    Expect(shop.Remaining(secondHolder) == 0 && shop.Remaining(teammate) == 0, "持票者首次购物失败不发券");
    shop.Complete(firstHolder, success: true, usedDiscount: false, hasReceipt: true);
    Expect(shop.Remaining(firstHolder) == 0 && shop.Remaining(secondHolder) == 1 && shop.Remaining(teammate) == 1,
        "甲首次成功购物，乙和丙各得一次，甲本人没有优惠");
    shop.Complete(secondHolder, success: false, usedDiscount: true, hasReceipt: true);
    Expect(shop.Remaining(secondHolder) == 1 && shop.Remaining(firstHolder) == 0 && shop.Remaining(teammate) == 1,
        "乙取消删牌，自己的券保留，也不会向甲或丙发券");
    shop.Complete(secondHolder, success: true, usedDiscount: true, hasReceipt: true);
    Expect(shop.Remaining(firstHolder) == 1 && shop.Remaining(secondHolder) == 0 && shop.Remaining(teammate) == 2,
        "乙用掉甲给的券时也可首次发券，丙累计两次");
    shop.Complete(firstHolder, success: true, usedDiscount: true, hasReceipt: true);
    shop.Complete(secondHolder, success: true, usedDiscount: false, hasReceipt: true);
    Expect(shop.Remaining(firstHolder) == 0 && shop.Remaining(secondHolder) == 0 && shop.Remaining(teammate) == 2,
        "两名持票者再次购物都不会重复发券");
    shop.Complete(teammate, success: true, usedDiscount: true, hasReceipt: false);
    Expect(shop.Remaining(teammate) == 1, "丙第一笔仅用一次，另一笔优惠留给下次购物");
    shop.Complete(teammate, success: true, usedDiscount: true, hasReceipt: false);
    Expect(shop.Remaining(teammate) == 0, "丙第二笔用完两位队友发放的优惠");

    // 两位持票者同时按原价下单，两端按相反次序收到消息，但两人都应保留下次优惠。
    foreach (bool firstHolderArrivesFirst in new[] { true, false })
    {
        var simultaneous = new ReceiptDiscounts();
        ulong first = firstHolderArrivesFirst ? firstHolder : secondHolder;
        ulong second = firstHolderArrivesFirst ? secondHolder : firstHolder;
        simultaneous.Complete(first, success: true, usedDiscount: false, hasReceipt: true);
        simultaneous.Complete(second, success: true, usedDiscount: false, hasReceipt: true);
        Expect(simultaneous.Remaining(firstHolder) == 1 && simultaneous.Remaining(secondHolder) == 1
            && simultaneous.Remaining(teammate) == 2, "同时原价下单时两端按各自收到的顺序仍得相同余额");
    }

    // 慢端先收到丙的核销，再收到两位队友的发券；显示余量不能为负，但核销记录仍须保留。
    var delayed = new ReceiptDiscounts();
    delayed.Complete(teammate, success: true, usedDiscount: true, hasReceipt: false);
    Expect(delayed.Remaining(teammate) == 0, "先到的核销不会显示负数");
    delayed.Complete(firstHolder, success: true, usedDiscount: false, hasReceipt: true);
    Expect(delayed.Remaining(teammate) == 0, "迟到的第一张券抵消已发生的核销");
    delayed.Complete(secondHolder, success: true, usedDiscount: false, hasReceipt: true);
    Expect(delayed.Remaining(teammate) == 1, "后来发的第二张券仍可使用");

    var nextShop = new ReceiptDiscounts();
    Expect(nextShop.Remaining(teammate) == 0, "上家店的优惠已清零，丙打开删牌时没有可用次数");
    nextShop.Complete(firstHolder, success: true, usedDiscount: false, hasReceipt: true);
    bool discountAtConfirmation = nextShop.Remaining(teammate) > 0;
    Expect(discountAtConfirmation, "丙选牌期间甲在新店首次消费，确认删牌时已有优惠");
    nextShop.Complete(teammate, success: true, usedDiscount: discountAtConfirmation, hasReceipt: false);
    Expect(nextShop.Remaining(teammate) == 0 && nextShop.Remaining(secondHolder) == 1,
        "丙确认删牌只用掉自己新收到的优惠，乙的优惠仍在");
}

// 模拟原版先扣格挡、再扣生命的同一击，覆盖不足三点的尾数、刚好破盾和无法破盾。
foreach (var (damage, block, blockLeft, hpLost) in new[]
{
    (8, 0, 0, 8), (8, 1, 0, 7), (8, 3, 0, 7), (8, 4, 0, 6),
    (8, 24, 0, 0), (8, 25, 1, 0), (12, 36, 0, 0), (12, 37, 1, 0), (0, 3, 3, 0)
})
{
    decimal hit = ShieldDamage.AgainstBlock(damage, block);
    Expect(Math.Max(0, block - hit) == blockLeft && Math.Max(0, hit - block) == hpLost,
        $"破盾攻击 {damage} 点，目标 {block} 点格挡时，剩余格挡应为 {blockLeft}，生命损失应为 {hpLost}");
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

var scrap = new ScrapClaims<string, StatusCard>();
var drawnWound = new StatusCard("伤口");
var exhaustManually = new StatusCard("晕眩");
var unspentCopy = new StatusCard("晕眩");
Expect(ScrapClaims<string, StatusCard>.BlockPerCard == 3, "每次施加每张牌提供 3 点格挡");
Expect(!scrap.Active && !scrap.HasReward(drawnWound) && !scrap.RewardsFor(drawnWound).Any(),
    "未施加时，战斗牌堆中的状态牌没有奖励");
scrap.Exhaust(drawnWound, true);
scrap.Mark("静默猎手");
scrap.Mark("静默猎手");
scrap.Mark("故障机器人");
var shown = scrap.RewardsFor(drawnWound).ToDictionary();
Expect(scrap.Active && scrap.HasReward(drawnWound) && shown.Count == 2
    && shown["静默猎手"] == 6 && shown["故障机器人"] == 3,
    "战斗牌堆中的状态牌有奖励，同一施加者叠加，不同施加者分别领取");
scrap.Exhaust(exhaustManually, false);
Expect(scrap.HasReward(exhaustManually), "主动消耗不领取奖励，稍后因虚无消耗时仍可领取");
var generatedWound = new StatusCard("伤口");
scrap.Exhaust(drawnWound, true);
scrap.Exhaust(drawnWound, true);
Expect(scrap.Active && !scrap.HasReward(drawnWound) && !scrap.RewardsFor(drawnWound).Any(),
    "同一张实体牌的同一次施加只能领取一次，效果仍持续整个回合");
Expect(scrap.HasLabel(drawnWound) && scrap.LabelRewardsFor(drawnWound).Sum(entry => entry.Value) == 9,
    "因虚无移到消耗堆后仍显示回收标签与施加者格挡");
Expect(scrap.HasReward(generatedWound) && scrap.RewardsFor(generatedWound).Sum(entry => entry.Value) == 9,
    "施加后生成的同名副本可独立领取此前所有施加的奖励");
scrap.Exhaust(exhaustManually, true);
scrap.Mark("故障机器人");
shown = scrap.RewardsFor(drawnWound).ToDictionary();
Expect(shown.Count == 1 && shown["故障机器人"] == 3, "已经领取的牌只显示后来施加的奖励");
scrap.Exhaust(drawnWound, true);
scrap.Exhaust(generatedWound, true);
StatusCard[] statusCards = [drawnWound, exhaustManually, unspentCopy, generatedWound];
var payout = scrap.Settle(statusCards).ToDictionary();
Expect(payout.Count == 2 && payout["静默猎手"] == 18 && payout["故障机器人"] == 15,
    "结算按施加者汇总实际领取的格挡，包括已经领取的牌后来新增的一次施加");
Expect(!scrap.Active && !scrap.HasReward(unspentCopy) && !scrap.RewardsFor(unspentCopy).Any(),
    "回合结束后，尚未消耗的状态牌奖励到期");
Expect(statusCards.All(scrap.HasLabel) && scrap.LabelRewardsFor(drawnWound).ToDictionary()["故障机器人"] == 6,
    "回合末发放格挡后，已消耗和未消耗的状态牌均保留标签和施加者说明");
var enemyTurnWound = new StatusCard("伤口");
Expect(!scrap.HasLabel(enemyTurnWound) && !scrap.LabelRewardsFor(enemyTurnWound).Any(),
    "敌方行动时新生成的同名状态牌不继承回收");
scrap.Exhaust(unspentCopy, true);
Expect(scrap.Settle(statusCards).Length == 0 && scrap.HasLabel(unspentCopy),
    "回合末重复结算不会再次发盾或提前清除标签");
Expect(scrap.ExpireLabels() && statusCards.All(card => !scrap.HasLabel(card)) &&
    !scrap.LabelRewardsFor(drawnWound).Any() && !scrap.ExpireLabels(),
    "下一玩家方回合开始时统一移除旧标签与悬停说明");
scrap.Mark("静默猎手");
Expect(scrap.HasReward(drawnWound), "新回合重新施加后，同一张实体牌可领取新的奖励");
scrap.Exhaust(drawnWound, true);
payout = scrap.Settle(statusCards).ToDictionary();
Expect(payout.Count == 1 && payout["静默猎手"] == 3, "新回合只结算本回合领取的格挡");

// 模拟两名玩家先后清理手牌，按原版顺序先移牌、再通知消耗，最后统一结算。
var teamScrap = new ScrapClaims<string, StatusCard>();
teamScrap.Mark("小林");
List<StatusCard> firstHand = [new("伤口")];
List<StatusCard> secondHand = [new("晕眩")];
List<StatusCard> exhaustPile = [];
foreach (var hand in new[] { firstHand, secondHand })
{
    var status = hand.Single();
    hand.RemoveAt(0);
    exhaustPile.Add(status);
    teamScrap.Exhaust(status, true);
}
// 第一张牌又被其他效果移出了战斗，结算清单只剩第二张，已经记录的两份格挡仍须兑现。
exhaustPile.RemoveAt(0);
var teamPayout = teamScrap.Settle(exhaustPile).ToDictionary();
Expect(teamPayout.Count == 1 && teamPayout["小林"] == 6, "两名玩家的状态牌都已离手仍结算两份回收格挡");

Console.WriteLine($"{checks} battle rule checks passed.");

/// <summary>用联机编号模拟玩家座位，供传锅测试验证不同客户端的选择顺序。</summary>
sealed record Seat(ulong Id);

/// <summary>模拟带有牌名的状态牌，供回收测试构造同名但独立的卡牌实例。</summary>
sealed record StatusCard(string Name);

/// <summary>搭档首牌测试所需的三种出牌类型。</summary>
enum PlayedType { Attack, Skill, Power }
