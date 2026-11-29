using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using GwentAI;
using GwentCore;

namespace GwentNet;

/// <summary>
/// Online sözleşmeleri: iki istemci ve sunucu bunları paylaşır. Taşıma katmanından bağımsızdır (SignalR yalnız bunları taşır).
/// Koltuk: 0 = oda kuran (host), 1 = konuk; motordaki oyuncu numarasıyla aynıdır.
/// </summary>
public static class ProtocolInfo
{
    /// <summary>Mesaj biçimi değişince artırılır.</summary>
    public const int Number = 11;   // 11: Han Ligi tezgâh kilidi savaş sırasında da, depoya sığmayan fazla kart satılır (yanmaz); 10: Han Ligi hazırlıkta esneyen masa sınırı (fazlası kilitte tohumlu rastgele depoya/yanar), kart takası eylemi (HanActKind.SwapCards), online'da Hazır düğmesi yok; 9: Han Ligi eşleşmesi dönüşümlü fikstür + elenenin hayaleti, Odak 2, Yrden Aard'ı tutar ve pusu inişini erteler (simyayı değil), rakibin Boynuz/Kalkan satırı satır açılınca görünür; 8: Han Ligi Meta 2-3 dengesi (sınıfa göre eşikler, okul ve eşik etkileri, XP 5, round'a göre hasar eğrisi, güçlü yenilgi serisi); 7: Han Ligi tezgâh kilidi, özel kart satırı, savaş anında can kaybı, ortak süreler; 6: Han Ligi online (HanRoomState, HanSetup, HanBroadcast; sürüm özeti Han kartlarını da kapsar); 5: üç kişilik oda (RoomState.Capacity, MatchSetup.Seat2/Nick2, RoomSnapshot.Token2, eylemde Side); 2: online draft (RoomState.Draft, PlayerInfo.DraftPicks, SetDraft/DraftChoose); 3: oda lanetleri (RoomState/MatchSetup.Curses, SetCurses); 4: Kaer Morhen motoru (Deck rün/müttefik/avantaj alanları, yakma olayı "kimlik:güç")

    /// <summary>
    /// Sürüm kimliği = protokol numarası + kart verisinin özeti. Kart/kural farkı olan istemci odaya girmesin
    /// (iki taraf aynı kuralla oynamalı).
    /// </summary>
    public static string Version { get; } = Compute();

    /// <summary>
    /// Kimlik hesabı. Sayılar her zaman <see cref="CultureInfo.InvariantCulture"/> ile yazılır: Windows bölge ayarı (tr-TR "0,6", en-US "0.6")
    /// farklı iki bilgisayar aynı sürümde bile farklı kimlik üretmesin. Herkese açık: test başka kültürde yeniden hesaplayıp aynı çıktıyı doğrular.
    /// </summary>
    public static string Compute()
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        foreach (var c in CardCatalog.Default.All.OrderBy(c => c.Id, StringComparer.Ordinal))
            sb.Append(ci, $"{c.Id}|{c.Faction}|{c.Strength}|{c.Copies}|{string.Join(",", c.Abilities)}|{c.Hero}|{c.Row};");
        // Han Ligi: kart seti ve ayar sayıları (iki taraf aynı kuralla oynamalı)
        foreach (var d in HanLigi.CardSet.All.OrderBy(d => d.Id, StringComparer.Ordinal))
            sb.Append(ci, $"han:{d.Id}|{d.Tier}|{d.Power}|{d.Row}|{d.Ability}|{d.Special}|{d.Hero}|{string.Join(",", d.Tags)};");
        sb.Append(ci, $"han-tuning:{HanLigi.Tuning.Income},{HanLigi.Tuning.WinGold},{HanLigi.Tuning.InterestPer},{HanLigi.Tuning.InterestCap},{HanLigi.Tuning.XpCost},{HanLigi.Tuning.StartFocus},{HanLigi.Tuning.DamageMult},{HanLigi.Tuning.PveLater};");
        for (var s = -6; s <= 6; s++) sb.Append(ci, $"{HanLigi.Tuning.StreakGold(s)},");
        foreach (var t in Enum.GetValues<HanLigi.Tag>()) sb.Append(ci, $"{string.Join("/", HanLigi.Tuning.Breakpoints(t))},");
        sb.Append(ci, $"{HanLigi.Tuning.CatWinGold},{HanLigi.Tuning.ManticorePotionsFrom},{HanLigi.Tuning.DamageMode};");
        sb.Append(ci, $"focus:{HanLigi.Tuning.FocusCap},{HanLigi.Tuning.QuenRefund},{HanLigi.Tuning.YrdenBlocksAard},{HanLigi.Tuning.YrdenMode},{HanLigi.Tuning.YrdenCost},{HanLigi.Tuning.YrdenPotion},{HanLigi.Tuning.AmbushBase},{HanLigi.Tuning.YrdenAmbushPct};");
        for (var r = 1; r <= 30; r++) sb.Append(ci, $"{HanLigi.Tuning.DamageRamp(r)},");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return $"p{Number}-{Convert.ToHexString(hash, 0, 4).ToLowerInvariant()}";
    }
}

/// <summary>Oyuncunun seçtiği fraksiyon, lider ve deste. CardIds boşsa fraksiyonun "önerilen" destesi kullanılır.</summary>
public sealed record LoadoutDto(string Faction, string LeaderId, List<string>? CardIds = null, string? Avatar = null);

/// <summary>Oda oyuncusu. Draft odasında DraftPicks = seçilen kart sayısı (-1: henüz fraksiyon seçmedi), DraftFaction = seçtiği fraksiyon.</summary>
public sealed record PlayerInfo(string Nick, int Seat, bool Connected, bool Ready, LoadoutDto? Loadout, int DraftPicks = -1, string? DraftFaction = null, string? Avatar = null);

/// <summary>Oyuncunun kendi draft durumu (yalnız kendisine gider): fraksiyon, lider teklifi, seçilen lider, seçilen kartlar ve o anki 3 kartlık teklif.</summary>
public sealed record DraftDto(string? Faction, List<string> LeaderOffer, string? LeaderId, List<string> Picks, List<string> Offer);

public enum RoomPhase { Lobby, Playing, Finished }

/// <summary>Odanın herkese görünen durumu. YourSeat/YourToken her oyuncuya kendine özel doldurulur (token yeniden bağlanma anahtarıdır).</summary>
/// <summary>Draft: oda draft maçı (desteler masada kurulur); YourDraft oyuncunun kendi draft durumu. Curses: oda kuranın seçtiği lanetler.</summary>
/// <summary>Capacity: odadaki koltuk sayısı (2 klasik, 3 = üç kişilik maç, KURALLAR §24).</summary>
public sealed record RoomState(string Code, RoomPhase Phase, List<PlayerInfo> Players, int YourSeat, string YourToken, bool NextGen, int ActionCount,
    bool Draft = false, DraftDto? YourDraft = null, List<string>? Curses = null, int Capacity = 2);

/// <summary>
/// Maçın kurulumu: iki açık deste + tohum + lanetler. Aynı paket iki istemcide aynı <c>Game</c>'i kurar.
/// Ayna laneti online'da <b>deste takasıdır</b> ve sunucu kurulumu yazarken uygular (Seat0/Seat1 zaten takaslı gelir);
/// motora yalnız öteki lanetler gider, yoksa yerel Ayna (rakip = benim destem) bir de üstüne uygulanırdı.
/// </summary>
/// <remarks>Seat2/Nick2: üç kişilik maçta üçüncü koltuk (iki kişide null).</remarks>
public sealed record MatchSetup(int Seed, bool NextGen, LoadoutDto Seat0, LoadoutDto Seat1, string Nick0, string Nick1, int YourSeat, List<string>? Curses = null,
    LoadoutDto? Seat2 = null, string? Nick2 = null)
{
    public int PlayerCount => Seat2 != null ? 3 : 2;
    public LoadoutDto SeatOf(int seat) => seat switch { 0 => Seat0, 1 => Seat1, 2 => Seat2 ?? throw new ArgumentOutOfRangeException(nameof(seat)), _ => throw new ArgumentOutOfRangeException(nameof(seat)) };
    public string NickOf(int seat) => seat switch { 0 => Nick0, 1 => Nick1, 2 => Nick2 ?? "", _ => "" };

    /// <summary>Koltuk sırası (0, 1, 2) korunur: koltuk takası karıştırma sırasını değiştirir ve kopyaları ayrıştırır.</summary>
    public ReplayData ToReplay() => new()
    {
        MyFaction = Seat0.Faction, MyLeaderId = Seat0.LeaderId, MyDeckCards = Seat0.CardIds,
        OppFaction = Seat1.Faction, OppLeaderId = Seat1.LeaderId, OppDeckCards = Seat1.CardIds,
        ThirdFaction = Seat2?.Faction, ThirdLeaderId = Seat2?.LeaderId, ThirdDeckCards = Seat2?.CardIds,
        NextGen = NextGen, Seed = Seed, Curses = EngineCurses()
    };

    /// <summary>Motora giden lanetler: Ayna hariç (takas kurulumda yapıldı). Hiç yoksa null (eski kayıtlarla aynı).</summary>
    public List<string>? EngineCurses() =>
        Curses?.Where(c => c != GwentAI.Curses.Mirror).ToList() is { Count: > 0 } engine ? engine : null;
}

/// <summary>Sunucunun doğruladığı ve sıraladığı eylem. Seq 0'dan başlar, boşluk olamaz.</summary>
public sealed record ActionBroadcast(int Seq, int Player, ReplayAction Action);

/// <summary>
/// Devam eden bir maçın diske yazılabilen özeti (host tarafında): kurulum + o ana dek doğrulanmış eylemler + koltuk anahtarları.
/// Uygulama kapanıp açılınca oda bundan yeniden kurulur; iki oyuncu da aynı anahtarlarla geri döner.
/// </summary>
public sealed record RoomSnapshot(string Code, bool NextGen, MatchSetup Setup, List<ReplayAction> Actions, string Token0, string Token1, DateTime SavedAtUtc, string? Token2 = null);

public sealed record MatchResult(int? WinnerSeat, string Reason);

// ---------- Turnuva kaydı (host'ta diske yazılır; uygulama kapanınca turnuva buradan yeniden kurulur) ----------

public sealed record TPlayerSnapshot(string Nick, string Token, LoadoutDto? Loadout, string? Avatar, bool Eliminated, bool Forfeit, int Placement);

/// <summary>Bracket'teki bir eşleşme; oynanmakta olan maçın odası (kurulum + eylemler) <c>Room</c> içindedir, biten ya da başlamamış maçlarda null.</summary>
public sealed record TMatchSnapshot(int Round, int Index, int? A, int? B, int? Winner, RoomSnapshot? Room);

public sealed record TournamentSnapshot(string Code, bool NextGen, int MaxPlayers, int EntryFee, TournamentRules Rules,
    List<TPlayerSnapshot> Players, List<TMatchSnapshot> Matches, DateTime SavedAtUtc);

/// <summary>İzleyiciye giden maç kurulumu: iki açık deste + tohum, izleyici ellerin görünüp görünmeyeceği (turnuva kuralı) ve eşleşme konumu.</summary>
public sealed record SpectateSetup(MatchSetup Setup, bool ShowHands, int TournamentRound, int TournamentIndex);

// ---------- Turnuva ----------

public enum TournamentPhase { Lobby, Running, Finished }

/// <summary>Turnuva çeşidi: Free = kuralsız; Faction = herkes aynı fraksiyonu oynar (deste/lider serbest); FixedDeck = herkes host'un seçtiği aynı desteyi oynar.</summary>
public enum TournamentRuleKind { Free, Faction, FixedDeck }

/// <summary>Turnuva kuralları (host bekleme odasında seçer; başlayınca kilitlenir). SpectatorHands: izleyiciler oyuncuların ellerini görür.</summary>
public sealed record TournamentRules(TournamentRuleKind Kind = TournamentRuleKind.Free, string? Faction = null, LoadoutDto? Deck = null, bool SpectatorHands = true);

/// <summary>Maçın canlı özeti (herkese açık bilgi: raund, galibiyet sayıları, anlık toplamlar, pas durumu). A/B = eşleşmedeki oyuncular.</summary>
public sealed record MatchLive(int Round, int WinsA, int WinsB, int TotalA, int TotalB, bool PassedA, bool PassedB, int Spectators, List<string> RoundScores);

/// <summary>Turnuva oyuncusu. Loadout turnuva başlayana dek yalnız kendine görünür; başlayınca herkese açılır. Placement: 1 şampiyon, 2 finalist, 3 yarı final...; 0 = henüz belli değil.</summary>
public sealed record TPlayerInfo(string Nick, bool Connected, bool Ready, bool Eliminated, LoadoutDto? Loadout, int Placement, string? Avatar = null);

/// <summary>Bracket'teki bir eşleşme. A/B oyuncu numaraları (null = henüz belli değil ya da bye); Status: waiting | ready | playing | done.</summary>
public sealed record TMatchInfo(int Round, int Index, int? A, int? B, int? Winner, string Status, bool ReadyA, bool ReadyB, MatchLive? Live = null);

/// <summary>Turnuvanın herkese görünen durumu. YourIndex/YourToken her oyuncuya özel doldurulur (token yeniden bağlanma anahtarıdır).</summary>
public sealed record TournamentState(string Code, TournamentPhase Phase, int MaxPlayers, bool NextGen, int EntryFee,
    List<TPlayerInfo> Players, List<TMatchInfo> Matches, int YourIndex, string YourToken, int? YourMatchRound, int? YourMatchIndex, TournamentRules? Rules = null); // Reason: normal | resigned | abandoned

// ---------- Han Ligi (online, 2-8 oyuncu; boş koltukları bot doldurur) ----------

/// <summary>Han odasının bir koltuğu. Bot koltukları maç başlarken eklenir (bekleme odasında yalnız insanlar).</summary>
public sealed record HanSeatInfo(string Nick, int Seat, bool Connected, bool Ready, bool Bot, string? Avatar);

/// <summary>Han odasının durumu: Size = maçtaki toplam koltuk (insanlar + botlar). YourSeat/YourToken kişiye özel.</summary>
public sealed record HanRoomState(string Code, RoomPhase Phase, int Size, List<HanSeatInfo> Seats, int YourSeat, string YourToken, int ActionCount);

/// <summary>Maç kurulumu: tohum + koltukların adı, bot olup olmadığı, portresi. Aynı paket her istemcide aynı <c>HanGame</c>'i kurar.</summary>
public sealed record HanSetup(int Seed, List<string> Names, List<bool> Bots, List<string?> Avatars, int YourSeat);

/// <summary>Sunucunun doğrulayıp sıraladığı Han eylemi. Seq 0'dan başlar, boşluk yok.</summary>
public sealed record HanBroadcast(int Seq, HanLigi.HanAction Action);

/// <summary>Han Ligi iletilerini alabilen istemci (eski <see cref="IGwentClient"/> uygulamaları değişmesin diye ayrı).</summary>
public interface IHanClient
{
    void OnHanState(HanRoomState state);
    void OnHanStarted(HanSetup setup);
    void OnHanAction(HanBroadcast action);
}

/// <summary>Sunucudan istemciye giden olaylar. SignalR'da istemci yöntemlerine karşılık gelir.</summary>
public interface IGwentClient
{
    void OnRoomState(RoomState state);
    void OnMatchStarted(MatchSetup setup);
    void OnActionApplied(ActionBroadcast action);
    void OnActionRejected(string reason, int expectedSeq);
    void OnMatchEnded(MatchResult result);
    /// <summary>code: opponent_disconnected | opponent_returned | rematch_requested | room_closed</summary>
    void OnNotice(string code, string text);
    void OnTournamentState(TournamentState state);
    /// <summary>İzleme: kurulum (her yeni maçta, rövanşta da), ardından geçmiş + canlı eylemler, sonunda sonuç.</summary>
    void OnSpectateStarted(SpectateSetup setup);
    void OnSpectateAction(ActionBroadcast action);
    void OnSpectateEnded(MatchResult result);
}

/// <summary>İstemci isteklerinin sonucu.</summary>
public readonly record struct Reply(bool Ok, string? Error = null, string? Value = null)
{
    public static Reply Success(string? value = null) => new(true, null, value);
    public static Reply Fail(string error) => new(false, error);
}

/// <summary>SignalR yöntem adları (sunucu → istemci). İki taraf aynı sabitleri kullanır.</summary>
public static class HubMethods
{
    public const string Path = "/gwent";
    public const string OnRoomState = nameof(OnRoomState);
    public const string OnMatchStarted = nameof(OnMatchStarted);
    public const string OnActionApplied = nameof(OnActionApplied);
    public const string OnActionRejected = nameof(OnActionRejected);
    public const string OnMatchEnded = nameof(OnMatchEnded);
    public const string OnNotice = nameof(OnNotice);
    public const string OnTournamentState = nameof(OnTournamentState);
    public const string OnSpectateStarted = nameof(OnSpectateStarted);
    public const string OnSpectateAction = nameof(OnSpectateAction);
    public const string OnSpectateEnded = nameof(OnSpectateEnded);
    public const string OnHanState = nameof(OnHanState);
    public const string OnHanStarted = nameof(OnHanStarted);
    public const string OnHanAction = nameof(OnHanAction);
}
