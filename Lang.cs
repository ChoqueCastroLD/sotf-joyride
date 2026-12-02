using UnityEngine.Localization.Settings;

namespace Joyride;

// Every word the mod shows, in the player's own game language (English when the game's language is not here).
static class Lang
{
    public const int ModeDrive = 0, ModeArm = 1, Move = 2, Turn = 3, Brake = 4, ToArm = 5, ToDrive = 6, GetOff = 7,
        Swing = 8, Boom = 9, Dig = 10, Drop = 11, Drive = 12, NoFuel = 13, Ride = 14, AddFuel = 15, Push = 16,
        TakeMotor = 17, FitMotor = 18, ModeBoat = 19, Empty = 20, Fuel = 21, DropMotor = 22, NeedMotor = 23, Paddle = 24, Motor = 25;

    static readonly Dictionary<string, string[]> Packs = new()
    {
        ["en"] = new[]
        {
            "Drive", "Arm", "Forward / reverse", "Turn", "Brake", "Arm mode", "Drive mode", "Get off",
            "Swing the cab", "Boom up / down", "Dig · grab", "Open · drop", "Drive", "No fuel", "Ride", "Add fuel", "Push",
            "Pick up the motor", "Fit the motor", "Boat", "EMPTY", "FUEL", "Put down",
            "Needs a motor", "Paddle", "Outboard motor",
        },
        ["es"] = new[]
        {
            "Conducir", "Brazo", "Avanzar / retroceder", "Girar", "Frenar", "Modo brazo", "Modo conducir", "Bajar",
            "Girar la cabina", "Subir / bajar pluma", "Cavar · agarrar", "Abrir · soltar", "Conducir", "Sin combustible", "Subir", "Echar combustible", "Empujar",
            "Recoger el motor", "Poner el motor", "Bote", "VACÍO", "COMBUSTIBLE", "Soltar",
            "Necesita un motor", "Remar", "Motor fuera de borda",
        },
        ["de"] = new[]
        {
            "Fahren", "Arm", "Vor / zurück", "Lenken", "Bremsen", "Armmodus", "Fahrmodus", "Aussteigen",
            "Kabine schwenken", "Ausleger heben / senken", "Graben · greifen", "Öffnen · loslassen", "Fahren", "Kein Treibstoff", "Mitfahren", "Tanken", "Schieben",
            "Motor aufheben", "Motor anbauen", "Boot", "LEER", "TREIBSTOFF", "Ablegen",
            "Braucht einen Motor", "Paddeln", "Außenbordmotor",
        },
        ["fr"] = new[]
        {
            "Conduite", "Bras", "Avancer / reculer", "Tourner", "Freiner", "Mode bras", "Mode conduite", "Descendre",
            "Pivoter la cabine", "Monter / baisser la flèche", "Creuser · saisir", "Ouvrir · lâcher", "Conduire", "Plus de carburant", "Monter", "Faire le plein", "Pousser",
            "Ramasser le moteur", "Installer le moteur", "Bateau", "VIDE", "CARBURANT", "Poser",
            "Il faut un moteur", "Pagayer", "Moteur hors-bord",
        },
        ["it"] = new[]
        {
            "Guida", "Braccio", "Avanti / indietro", "Sterzare", "Frenare", "Modalità braccio", "Modalità guida", "Scendere",
            "Ruotare la cabina", "Alzare / abbassare il braccio", "Scavare · afferrare", "Aprire · lasciare", "Guidare", "Niente carburante", "Salire", "Fare rifornimento", "Spingere",
            "Raccogli il motore", "Monta il motore", "Barca", "VUOTO", "CARBURANTE", "Posa",
            "Serve un motore", "Remare", "Motore fuoribordo",
        },
        ["pt"] = new[]
        {
            "Dirigir", "Braço", "Avançar / recuar", "Virar", "Frear", "Modo braço", "Modo dirigir", "Descer",
            "Girar a cabine", "Subir / descer a lança", "Cavar · agarrar", "Abrir · soltar", "Dirigir", "Sem combustível", "Subir", "Abastecer", "Empurrar",
            "Pegar o motor", "Instalar o motor", "Barco", "VAZIO", "COMBUSTÍVEL", "Largar",
            "Precisa de um motor", "Remar", "Motor de popa",
        },
        ["ru"] = new[]
        {
            "Езда", "Стрела", "Вперёд / назад", "Поворот", "Тормоз", "Режим стрелы", "Режим езды", "Выйти",
            "Повернуть кабину", "Стрела вверх / вниз", "Копать · хватать", "Открыть · бросить", "Сесть за руль", "Нет топлива", "Сесть", "Заправить", "Толкать",
            "Взять мотор", "Поставить мотор", "Лодка", "ПУСТО", "ТОПЛИВО", "Положить",
            "Нужен мотор", "Грести", "Лодочный мотор",
        },
        ["pl"] = new[]
        {
            "Jazda", "Ramię", "Naprzód / wstecz", "Skręt", "Hamulec", "Tryb ramienia", "Tryb jazdy", "Wysiądź",
            "Obróć kabinę", "Wysięgnik w górę / w dół", "Kop · chwyć", "Otwórz · upuść", "Prowadź", "Brak paliwa", "Wsiądź", "Zatankuj", "Pchaj",
            "Podnieś silnik", "Zamontuj silnik", "Łódź", "PUSTO", "PALIWO", "Odłóż",
            "Potrzebny silnik", "Wiosłuj", "Silnik zaburtowy",
        },
        ["ja"] = new[]
        {
            "走行", "アーム", "前進 / 後退", "旋回", "ブレーキ", "アームモード", "走行モード", "降りる",
            "キャビン旋回", "ブーム上げ / 下げ", "掘る・つかむ", "開く・放す", "運転する", "燃料なし", "乗る", "給油する", "押す",
            "モーターを拾う", "モーターを取り付ける", "ボート", "空", "燃料", "置く",
            "モーターが必要", "漕ぐ", "船外機",
        },
        ["ko"] = new[]
        {
            "주행", "암", "전진 / 후진", "회전", "브레이크", "암 모드", "주행 모드", "내리기",
            "캐빈 회전", "붐 올리기 / 내리기", "파기 · 잡기", "열기 · 놓기", "운전하기", "연료 없음", "타기", "연료 넣기", "밀기",
            "모터 줍기", "모터 달기", "보트", "비었음", "연료", "내려놓기",
            "모터가 필요함", "노 젓기", "선외기",
        },
        ["zh"] = new[]
        {
            "驾驶", "机械臂", "前进 / 后退", "转向", "刹车", "机械臂模式", "驾驶模式", "下车",
            "旋转驾驶室", "升降动臂", "挖掘 · 抓取", "张开 · 放下", "驾驶", "没有燃料", "乘坐", "加油", "推动",
            "捡起马达", "安装马达", "船", "空", "燃料", "放下",
            "需要马达", "划桨", "舷外马达",
        },
        ["zh-Hant"] = new[]
        {
            "駕駛", "機械臂", "前進 / 後退", "轉向", "煞車", "機械臂模式", "駕駛模式", "下車",
            "旋轉駕駛室", "升降動臂", "挖掘 · 抓取", "張開 · 放下", "駕駛", "沒有燃料", "乘坐", "加油", "推動",
            "撿起馬達", "安裝馬達", "船", "空", "燃料", "放下",
            "需要馬達", "划槳", "舷外馬達",
        },
        ["tr"] = new[]
        {
            "Sürüş", "Kol", "İleri / geri", "Dön", "Fren", "Kol modu", "Sürüş modu", "İn",
            "Kabini döndür", "Bomu kaldır / indir", "Kaz · tut", "Aç · bırak", "Sür", "Yakıt yok", "Bin", "Yakıt koy", "İt",
            "Motoru al", "Motoru tak", "Tekne", "BOŞ", "YAKIT", "Bırak",
            "Motor gerekli", "Kürek çek", "Dıştan takma motor",
        },
        ["cs"] = new[]
        {
            "Jízda", "Rameno", "Vpřed / vzad", "Zatáčet", "Brzda", "Režim ramene", "Režim jízdy", "Vystoupit",
            "Otočit kabinu", "Výložník nahoru / dolů", "Kopat · chytit", "Otevřít · pustit", "Řídit", "Bez paliva", "Nastoupit", "Natankovat", "Tlačit",
            "Zvednout motor", "Namontovat motor", "Člun", "PRÁZDNÁ", "PALIVO", "Položit",
            "Chybí motor", "Pádlovat", "Přívěsný motor",
        },
        ["sv"] = new[]
        {
            "Kör", "Arm", "Framåt / bakåt", "Sväng", "Broms", "Armläge", "Körläge", "Kliv av",
            "Vrid hytten", "Bom upp / ner", "Gräv · grip", "Öppna · släpp", "Kör", "Inget bränsle", "Åk med", "Tanka", "Knuffa",
            "Ta upp motorn", "Montera motorn", "Båt", "TOM", "BRÄNSLE", "Lägg ner",
            "Behöver en motor", "Paddla", "Utombordsmotor",
        },
        ["fi"] = new[]
        {
            "Ajo", "Puomi", "Eteen / taakse", "Käänny", "Jarru", "Puomitila", "Ajotila", "Poistu",
            "Käännä ohjaamoa", "Puomi ylös / alas", "Kaiva · tartu", "Avaa · pudota", "Aja", "Ei polttoainetta", "Kyytiin", "Tankkaa", "Työnnä",
            "Nosta moottori", "Asenna moottori", "Vene", "TYHJÄ", "POLTTOAINE", "Laske maahan",
            "Tarvitsee moottorin", "Meloa", "Perämoottori",
        },
    };

    static string[] _cached;
    static string _cachedCode;

    static string[] Current
    {
        get
        {
            string code;
            try { code = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "en"; }
            catch { code = "en"; }
            if (code == _cachedCode && _cached != null) return _cached;
            _cachedCode = code;
            // (Traditional Chinese has its own pack; everything else goes by its language.)
            var key = code.StartsWith("zh") && (code.Contains("Hant") || code.EndsWith("TW") || code.EndsWith("HK")) ? "zh-Hant" : code.Split('-')[0];
            return _cached = Packs.TryGetValue(code, out var p) || Packs.TryGetValue(key, out p) ? p : Packs["en"];
        }
    }

    public static string T(int i)
    {
        var p = Current;
        return i < p.Length ? p[i] : Packs["en"][i];
    }
}
