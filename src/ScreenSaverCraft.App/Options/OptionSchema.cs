using ScreenSaverCraft.Core;

namespace ScreenSaverCraft.App.Options;

internal enum FieldType { Integer, Number, Color, Text, Font, Boolean, Select, MediaList, ImageAsset, AudioAsset }

internal sealed record SelectItem(string Value, string Label);

internal sealed record OptionField(
    string Key,
    string Label,
    FieldType Type,
    double Min = 0,
    double Max = 100,
    double Step = 1,
    IReadOnlyList<SelectItem>? Items = null,
    string Hint = "");

internal sealed record TemplateInfo(string Id, string Name, string Icon, string Description);

internal static class TemplateCatalog
{
    public static readonly IReadOnlyList<TemplateInfo> Items =
    [
        new(Templates.Starfield, "별빛", "✦", "우주를 향해 날아가는 별들"),
        new(Templates.Bubbles, "버블", "◯", "떠오르는 투명한 방울"),
        new(Templates.Matrix, "매트릭스", "0", "흐르는 문자 폭포"),
        new(Templates.Particles, "파티클", "✺", "방사·중력·와류 입자"),
        new(Templates.Slideshow, "사진 슬라이드", "▣", "이미지를 전환하며 표시"),
        new(Templates.Video, "영상 / GIF", "▶", "영상 또는 GIF 반복 재생"),
        new(Templates.ClockText, "시계 / 문구", "◷", "시간, 날짜, 사용자 문구"),
        new(Templates.Aurora, "오로라", "≋", "흔들리는 빛의 커튼"),
        new(Templates.Snow, "눈내림", "❄", "바람에 흩날리는 눈송이"),
        new(Templates.Fireworks, "불꽃놀이", "✺", "하늘을 수놓는 폭발"),
        new(Templates.AiArt, "AI 아트", "✧", "AI가 제안한 색상과 문구의 빛 흐름"),
        new(Templates.ThreeDShape, "3D 도형", "◇", "깊이감 있게 회전하는 입체 도형"),
        new(Templates.ThreeDGalaxy, "3D 은하", "✺", "나선팔과 별 구름이 있는 입체 은하"),
        new(Templates.ThreeDParticles, "3D 파티클", "✧", "3D 공간을 도는 입자 구름"),
        new(Templates.Planet, "행성", "◉", "고리와 위성이 있는 행성, 성운 배경")
    ];

    public static TemplateInfo Get(string id) => Items.FirstOrDefault(t => t.Id == id) ?? Items[0];
}

internal static class OptionSchema
{
    private static readonly OptionField[] Common =
    [
        new("BackgroundColor", "배경색", FieldType.Color, Hint: "예: #05070F"),
        new("MaxFps", "최대 FPS", FieldType.Integer, 15, 120, 1),
        new("LockOnExit", "종료 시 컴퓨터 잠금", FieldType.Boolean),
        new("Bloom", "블룸", FieldType.Number, 0, 1, 0.05, Hint: "밝은 영역을 부드럽게 번지게 합니다."),
        new("Vignette", "비네트", FieldType.Number, 0, 1, 0.05, Hint: "가장자리를 어둡게 만듭니다."),
        new("Grain", "그레인", FieldType.Number, 0, 1, 0.05, Hint: "필름 같은 미세 노이즈를 더합니다.")
    ];

    // 워터마크는 화면 위에 겹쳐 그리는 마지막 단계이므로 옵션 목록에서도 항상 맨 끝에 둔다.
    private static readonly OptionField[] Watermark =
    [
        new("WatermarkText", "워터마크 문구", FieldType.Text, Hint: "예: © AhBiYout (비우면 표시하지 않음)"),
        new("WatermarkImage", "워터마크 이미지", FieldType.ImageAsset, Hint: "투명 PNG 로고를 권장합니다"),
        new("WatermarkPosition", "워터마크 위치", FieldType.Select, Items:
        [
            new SelectItem("none", "숨김"), new SelectItem("topleft", "왼쪽 위"),
            new SelectItem("top", "위쪽 가운데"), new SelectItem("topright", "오른쪽 위"),
            new SelectItem("left", "가운데 왼쪽"), new SelectItem("center", "가운데"),
            new SelectItem("right", "가운데 오른쪽"), new SelectItem("bottomleft", "왼쪽 아래"),
            new SelectItem("bottom", "아래쪽 가운데"), new SelectItem("bottomright", "오른쪽 아래")
        ]),
        new("WatermarkColor", "워터마크 글자색", FieldType.Color),
        new("WatermarkOpacity", "워터마크 불투명도", FieldType.Number, 0, 1, 0.05),
        new("WatermarkFontSize", "워터마크 글자 크기", FieldType.Integer, 12, 96, 2),
        new("WatermarkImageScale", "워터마크 이미지 크기", FieldType.Number, 0.05, 0.6, 0.05),
        new("WatermarkFontFamily", "워터마크 글꼴", FieldType.Font, Hint: "비우면 화면 글꼴을 사용합니다"),
        new("WatermarkBold", "워터마크 굵게", FieldType.Boolean),
        new("WatermarkItalic", "워터마크 기울임", FieldType.Boolean),
        new("WatermarkRotation", "워터마크 회전(도)", FieldType.Integer, -45, 45, 1),
        new("WatermarkMargin", "워터마크 여백", FieldType.Integer, 0, 120, 2),
        new("WatermarkShadow", "워터마크 그림자", FieldType.Boolean)
    ];

    private static readonly OptionField[] Motion =
    [
        new("Count", "개수", FieldType.Integer, 20, 500, 10),
        new("Speed", "속도", FieldType.Number, 0.1, 4, 0.1),
        new("Size", "크기", FieldType.Integer, 1, 30, 1),
        new("PrimaryColor", "주 색상", FieldType.Color),
        new("SecondaryColor", "보조 색상", FieldType.Color),
        new("Trail", "잔상", FieldType.Number, 0, 1, 0.02),
        new("Spread", "퍼짐", FieldType.Number, 0.2, 3, 0.1)
    ];

    public static IReadOnlyList<OptionField> For(string template)
    {
        var fields = new List<OptionField>(Common);
        switch (template)
        {
            case Templates.Starfield:
                fields.InsertRange(0, Motion);
                fields.AddRange(
                [
                    new("Nebula", "성운 배경", FieldType.Boolean),
                    new("Twinkle", "별 깜빡임", FieldType.Number, 0, 1, 0.05),
                    new("NebulaDrift", "성운 흐름", FieldType.Number, 0, 1, 0.05),
                    new("ShootingStars", "유성", FieldType.Boolean)
                ]);
                break;
            case Templates.Bubbles:
                fields.InsertRange(0, Motion);
                fields.AddRange(
                [
                    new("BubblePop", "터짐 효과", FieldType.Boolean),
                    new("BubbleLife", "수명(초)", FieldType.Number, 2, 20, 0.5),
                    new("BubbleHighlight", "하이라이트", FieldType.Number, 0, 1, 0.05),
                    new("BubbleDepth", "깊이 층", FieldType.Integer, 1, 3, 1)
                ]);
                break;
            case Templates.Matrix:
                fields.InsertRange(0, Motion);
                fields.AddRange(
                [
                    new("MatrixCharacters", "문자 셋", FieldType.Text),
                    new("MatrixGlow", "머리 글자 글로우", FieldType.Number, 0, 1, 0.05),
                    new("MatrixGlitch", "글리치 빈도", FieldType.Number, 0, 1, 0.02),
                    new("MatrixMutation", "문자 변이", FieldType.Number, 0, 1, 0.05)
                ]);
                break;
            case Templates.Particles:
                fields.InsertRange(0, Motion);
                fields.AddRange(
                [
                    new OptionField("ParticleMode", "입자 방식", FieldType.Select, Items:
                    [
                        new SelectItem("0", "방사"), new SelectItem("1", "중력"), new SelectItem("2", "와류"),
                        new SelectItem("3", "궤도"), new SelectItem("4", "나비")
                    ]),
                    new("ParticleTrail", "꼬리 길이", FieldType.Number, 0, 1, 0.05),
                    new("ParticleWind", "바람", FieldType.Number, -2, 2, 0.1),
                    new("ParticleGlow", "글로우", FieldType.Number, 0, 1, 0.05)
                ]);
                break;
            case Templates.Slideshow:
                fields.InsertRange(0,
                [
                    new("MediaFiles", "이미지", FieldType.MediaList),
                    new("Transition", "전환 효과", FieldType.Select, Items:
                    [
                        new SelectItem("fade", "페이드"), new SelectItem("slide", "슬라이드"),
                        new SelectItem("zoom", "줌"), new SelectItem("blur", "블러"),
                        new SelectItem("fadezoom", "페이드+줌"), new SelectItem("none", "없음")
                    ]),
                    new("KenBurns", "Ken Burns", FieldType.Boolean),
                    new("KenBurnsStyle", "Ken Burns 방식", FieldType.Select, Items:
                    [
                        new SelectItem("in", "확대"), new SelectItem("out", "축소"),
                        new SelectItem("pan", "이동")
                    ]),
                    new("BlurBackground", "배경 블러", FieldType.Boolean),
                    new("Shuffle", "셔플", FieldType.Boolean),
                    new("SlideDuration", "표시 시간(초)", FieldType.Number, 1, 30, 0.5),
                    new("TransitionDuration", "전환 시간(초)", FieldType.Number, 0, 5, 0.1),
                    new("FitMode", "채우기", FieldType.Select, Items:
                    [
                        new SelectItem("contain", "비율 유지"), new SelectItem("cover", "화면 채움"),
                        new SelectItem("stretch", "늘리기")
                    ]),
                    new("Loop", "반복", FieldType.Boolean),
                    new("BackgroundMusic", "배경 음악", FieldType.AudioAsset, Hint: "슬라이드 위에 재생할 음악 파일"),
                    new("BackgroundMusicVolume", "배경 음악 볼륨", FieldType.Number, 0, 1, 0.05),
                    new("BackgroundMusicLoop", "배경 음악 반복", FieldType.Boolean)
                ]);
                break;
            case Templates.Video:
                fields.InsertRange(0,
                [
                    new("MediaFiles", "영상 / GIF", FieldType.MediaList),
                    new("Mute", "음소거", FieldType.Boolean),
                    new("BackgroundMusic", "배경 음악", FieldType.AudioAsset, Hint: "영상 위에 재생할 음악 파일"),
                    new("BackgroundMusicVolume", "배경 음악 볼륨", FieldType.Number, 0, 1, 0.05),
                    new("BackgroundMusicLoop", "배경 음악 반복", FieldType.Boolean),
                    new("PlaybackRate", "재생 속도", FieldType.Number, 0.25, 3, 0.25),
                    new("BlurBackground", "배경 블러", FieldType.Boolean),
                    new("Shuffle", "셔플", FieldType.Boolean),
                    new("GifFps", "GIF FPS (0=원본)", FieldType.Number, 0, 30, 1),
                    new("FitMode", "표시 방식", FieldType.Select, Items:
                    [
                        new SelectItem("contain", "비율 유지"), new SelectItem("cover", "화면 채움"),
                        new SelectItem("stretch", "늘리기")
                    ]),
                    new("Loop", "반복", FieldType.Boolean)
                ]);
                break;
            case Templates.ClockText:
                fields.InsertRange(0,
                [
                    new("Text", "문구", FieldType.Text, Hint: "여러 줄은 | 로 구분"),
                    new("ClockDesign", "시계 디자인", FieldType.Select, Items:
                    [
                        new SelectItem("auto", "자동 (아날로그 스위치)"),
                        new SelectItem("digital", "디지털"),
                        new SelectItem("analog", "아날로그"),
                        new SelectItem("flip", "플립 카드"),
                        new SelectItem("minimal", "미니멀 라인"),
                        new SelectItem("rings", "링 프로그레스"),
                        new SelectItem("binary", "바이너리 도트"),
                        new SelectItem("word", "워드 클록"),
                        new SelectItem("neon", "네온 사인")
                    ]),
                    new("AnalogClock", "아날로그 시계 (자동)", FieldType.Boolean),
                    new("TextGlow", "문구 글로우", FieldType.Number, 0, 1, 0.05),
                    new("FontFamilyName", "글꼴", FieldType.Font, Hint: "시스템에 설치된 글꼴을 선택하거나 직접 입력"),
                    new("FontSize", "글자 크기", FieldType.Integer, 16, 200, 4),
                    new("ShowClock", "시계 표시", FieldType.Boolean),
                    new("ShowDate", "날짜 표시", FieldType.Boolean),
                    new("ShowSeconds", "초 표시", FieldType.Boolean),
                    new("Use24Hour", "24시간제", FieldType.Boolean),
                    new("AnalogSweep", "부드러운 초침", FieldType.Boolean),
                    new("ClockPosition", "위치", FieldType.Select, Items:
                    [
                        new SelectItem("topleft", "위쪽 왼쪽"), new SelectItem("top", "위쪽 가운데"),
                        new SelectItem("topright", "위쪽 오른쪽"),
                        new SelectItem("left", "가운데 왼쪽"), new SelectItem("center", "가운데"),
                        new SelectItem("right", "가운데 오른쪽"),
                        new SelectItem("bottomleft", "아래쪽 왼쪽"), new SelectItem("bottom", "아래쪽 가운데"),
                        new SelectItem("bottomright", "아래쪽 오른쪽")
                    ]),
                    new("TextAlignment", "문구 정렬", FieldType.Select, Items:
                    [
                        new SelectItem("left", "왼쪽"), new SelectItem("center", "가운데"),
                        new SelectItem("right", "오른쪽")
                    ]),
                    new("LineSpacing", "줄 간격", FieldType.Number, 0.6, 2.0, 0.05),
                    new("DateFormat", "날짜 형식", FieldType.Select, Items:
                    [
                        new SelectItem("ko", "한글 요일"), new SelectItem("long", "한글 날짜"),
                        new SelectItem("iso", "ISO"), new SelectItem("short", "짧게")
                    ]),
                    new("TextOutline", "문구 외곽선", FieldType.Number, 0, 1, 0.05),
                    new("ClockMode", "시계 모드", FieldType.Select, Items:
                    [
                        new SelectItem("time", "현재 시각"),
                        new SelectItem("countdown", "카운트다운"),
                        new SelectItem("timer", "경과 타이머")
                    ]),
                    new("ClockSpanMinutes", "카운트다운(분)", FieldType.Integer, 1, 720, 1),
                    new("ClockExtraZones", "추가 시간대(UTC)", FieldType.Text,
                        Hint: "쉼표로 구분, 예: 9,-5,5.5 (최대 4개)"),
                    new("DigitalBlink", "디지털 콜론 깜빡임", FieldType.Boolean),
                    new("DigitalShadow", "디지털 그림자", FieldType.Boolean),
                    new("AnalogNumerals", "아날로그 숫자", FieldType.Boolean),
                    new("AnalogTicks", "아날로그 눈금 수", FieldType.Integer, 0, 60, 5),
                    new("AnalogSecondHand", "아날로그 초침", FieldType.Boolean),
                    new("FlipCorner", "플립 모서리", FieldType.Number, 0, 0.3, 0.02),
                    new("FlipSplitLine", "플립 분할선", FieldType.Boolean),
                    new("FlipShadow", "플립 그림자", FieldType.Number, 0, 1, 0.05),
                    new("MinimalLineWeight", "미니멀 선 굵기", FieldType.Number, 0.5, 4, 0.1),
                    new("MinimalDots", "미니멀 점 장식", FieldType.Boolean),
                    new("RingThickness", "링 두께", FieldType.Number, 0.02, 0.2, 0.01),
                    new("RingTicks", "링 눈금 수", FieldType.Integer, 0, 60, 5),
                    new("RingGlow", "링 글로우", FieldType.Number, 0, 1, 0.05),
                    new("BinaryDotScale", "2진 점 크기", FieldType.Number, 0.5, 2, 0.1),
                    new("BinaryLabels", "2진 행 레이블", FieldType.Boolean),
                    new("BinaryDigits", "2진 숫자 표시", FieldType.Boolean),
                    new("WordUnderline", "워드 밑줄", FieldType.Boolean),
                    new("WordSecondsDot", "워드 초 점", FieldType.Boolean),
                    new("NeonGlow", "네온 글로우", FieldType.Number, 0, 2, 0.1),
                    new("NeonFlicker", "네온 깜빡임", FieldType.Number, 0, 1, 0.05),
                    new("NeonFrame", "네온 프레임", FieldType.Boolean),
                    new("PrimaryColor", "강조 색상", FieldType.Color),
                    new("SecondaryColor", "보조 색상", FieldType.Color),
                    new("Trail", "잔상", FieldType.Number, 0, 1, 0.02)
                ]);
                break;
            case Templates.Aurora:
                fields.InsertRange(0,
                [
                    new("Count", "리본 수", FieldType.Integer, 2, 16, 1),
                    new("Speed", "흐름 속도", FieldType.Number, 0.1, 4, 0.1),
                    new("Spread", "파동 진폭", FieldType.Number, 0.2, 3, 0.1),
                    new("Palette", "색상 팔레트", FieldType.Text, Hint: "#RRGGBB를 쉼표로 구분"),
                    new("AuroraGlow", "글로우", FieldType.Number, 0, 1, 0.05),
                    new("AuroraStars", "배경 별", FieldType.Boolean),
                    new("AuroraReflection", "지면 반사", FieldType.Boolean),
                    new("Trail", "잔상", FieldType.Number, 0, 1, 0.02)
                ]);
                break;
            case Templates.Snow:
                fields.InsertRange(0,
                [
                    new("Count", "눈 개수", FieldType.Integer, 20, 800, 20),
                    new("Speed", "낙하 속도", FieldType.Number, 0.1, 4, 0.1),
                    new("SnowWind", "바람 강도", FieldType.Number, -2, 2, 0.1),
                    new("SnowMinSize", "최소 크기", FieldType.Integer, 1, 20, 1),
                    new("SnowMaxSize", "최대 크기", FieldType.Integer, 2, 30, 1),
                    new("SnowSway", "흔들림", FieldType.Number, 0, 2, 0.1),
                    new("SnowGradient", "배경 그라디언트", FieldType.Boolean),
                    new("SnowGust", "돌풍", FieldType.Number, 0, 2, 0.1),
                    new("SnowAccumulate", "바닥 적설", FieldType.Boolean),
                    new("PrimaryColor", "눈 색상", FieldType.Color),
                    new("SecondaryColor", "원거리 색상", FieldType.Color),
                    new("Trail", "잔상", FieldType.Number, 0, 1, 0.02)
                ]);
                break;
            case Templates.Fireworks:
                fields.InsertRange(0,
                [
                    new("LaunchInterval", "발사 간격(초)", FieldType.Number, 0.3, 5, 0.1),
                    new("BurstParticles", "폭발 입자 수", FieldType.Integer, 20, 300, 10),
                    new("FireworksGravity", "중력", FieldType.Number, 0, 0.3, 0.01),
                    new("Palette", "색상 팔레트", FieldType.Text, Hint: "#RRGGBB를 쉼표로 구분"),
                    new OptionField("FireworkShape", "폭발 형태", FieldType.Select, Items:
                    [
                        new SelectItem("peony", "모란"), new SelectItem("ring", "링"),
                        new SelectItem("willow", "버드나무"), new SelectItem("palm", "야자")
                    ]),
                    new("FireworkSecondary", "2차 폭발", FieldType.Boolean),
                    new("FireworkFinale", "피날레", FieldType.Boolean),
                    new("Speed", "전체 속도", FieldType.Number, 0.1, 4, 0.1),
                    new("Trail", "잔상", FieldType.Number, 0, 1, 0.02)
                ]);
                break;
            case Templates.AiArt:
                fields.InsertRange(0,
                [
                    new("Palette", "색상 팔레트", FieldType.Text, Hint: "#RRGGBB를 쉼표로 구분"),
                    new("Count", "빛 방울 수", FieldType.Integer, 12, 200, 4),
                    new("Speed", "흐름 속도", FieldType.Number, 0.1, 4, 0.1),
                    new("Size", "방울 크기", FieldType.Integer, 2, 30, 1),
                    new("AiArtStyle", "움직임", FieldType.Select, Items:
                    [
                        new SelectItem("0", "흐르는 리본"), new SelectItem("1", "소용돌이"),
                        new SelectItem("2", "파동"), new SelectItem("3", "성운"),
                        new SelectItem("4", "궤도")
                    ]),
                    new("AiArtFlow", "흐름 강도", FieldType.Number, 0.2, 3, 0.1),
                    new("AiArtGlow", "글로우", FieldType.Number, 0, 1, 0.05),
                    new("AiArtPulse", "맥동", FieldType.Number, 0, 1, 0.05),
                    new("AiArtPaletteCycle", "팔레트 순환", FieldType.Number, 0, 1, 0.05),
                    new("AiArtTextMotion", "문구 움직임", FieldType.Select, Items:
                    [
                        new SelectItem("static", "고정"), new SelectItem("fade", "페이드"),
                        new SelectItem("slide", "슬라이드"), new SelectItem("pulse", "맥동")
                    ]),
                    new("Trail", "잔상", FieldType.Number, 0, 1, 0.02),
                    new("Text", "화면 문구", FieldType.Text),
                    new("AiArtShowText", "문구 표시", FieldType.Boolean),
                    new("FontFamilyName", "글꼴", FieldType.Font),
                    new("FontSize", "문구 크기", FieldType.Integer, 16, 120, 2)
                ]);
                break;
            case Templates.ThreeDShape:
                fields.InsertRange(0,
                [
                    new OptionField("ThreeDModel", "도형", FieldType.Select, Items:
                    [
                        new SelectItem("torus", "토러스"), new SelectItem("knot", "매듭"),
                        new SelectItem("sphere", "구"), new SelectItem("cube", "정육면체"),
                        new SelectItem("icosa", "정이십면체"), new SelectItem("random", "무작위")
                    ]),
                    new OptionField("ThreeDMode", "표현 방식", FieldType.Select, Items:
                    [
                        new SelectItem("solid", "채우기"), new SelectItem("wireframe", "와이어프레임"),
                        new SelectItem("points", "점")
                    ]),
                    new("ThreeDModelCount", "도형 개수", FieldType.Integer, 1, 12, 1),
                    new("Speed", "회전 속도", FieldType.Number, 0.1, 4, 0.1),
                    new("ThreeDCameraDistance", "카메라 거리", FieldType.Number, 2, 12, 0.2),
                    new("ThreeDTilt", "기울기", FieldType.Number, -1, 1, 0.05),
                    new("ThreeDGlow", "글로우", FieldType.Number, 0, 1, 0.05),
                    new OptionField("ThreeDMaterial", "재질", FieldType.Select, Items:
                    [
                        new SelectItem("matte", "무광"), new SelectItem("metal", "금속")
                    ]),
                    new("ThreeDOutline", "외곽선", FieldType.Number, 0, 1, 0.05),
                    new("ThreeDReflection", "바닥 반사", FieldType.Boolean),
                    new("ThreeDOrbit", "자동 공전", FieldType.Boolean),
                    new("PrimaryColor", "주 색상", FieldType.Color),
                    new("SecondaryColor", "보조 색상", FieldType.Color),
                    new("Trail", "잔상", FieldType.Number, 0, 1, 0.02)
                ]);
                break;
            case Templates.ThreeDGalaxy:
                fields.InsertRange(0,
                [
                    new("Count", "별 개수", FieldType.Integer, 40, 800, 20),
                    new("Speed", "회전 속도", FieldType.Number, 0.1, 4, 0.1),
                    new("ThreeDArms", "나선팔 수", FieldType.Integer, 2, 8, 1),
                    new("ThreeDCameraDistance", "카메라 거리", FieldType.Number, 2, 12, 0.2),
                    new("ThreeDTilt", "기울기", FieldType.Number, -1, 1, 0.05),
                    new("Palette", "색상 팔레트", FieldType.Text, Hint: "#RRGGBB를 쉼표로 구분"),
                    new("ThreeDGlow", "글로우", FieldType.Number, 0, 1, 0.05),
                    new("ThreeDDifferential", "차등 자전", FieldType.Number, 0, 1, 0.05),
                    new("ThreeDDust", "먼지 레인", FieldType.Number, 0, 1, 0.05),
                    new("ThreeDOrbit", "자동 공전", FieldType.Boolean),
                    new("Trail", "잔상", FieldType.Number, 0, 1, 0.02)
                ]);
                break;
            case Templates.ThreeDParticles:
                fields.InsertRange(0,
                [
                    new("Count", "입자 수", FieldType.Integer, 40, 800, 20),
                    new("Speed", "회전 속도", FieldType.Number, 0.1, 4, 0.1),
                    new OptionField("ThreeDParticleMode", "입자 방식", FieldType.Select, Items:
                    [
                        new SelectItem("orbit", "궤도"), new SelectItem("vortex", "와류"),
                        new SelectItem("fountain", "분수")
                    ]),
                    new("ThreeDCameraDistance", "카메라 거리", FieldType.Number, 2, 12, 0.2),
                    new("ThreeDTilt", "기울기", FieldType.Number, -1, 1, 0.05),
                    new("Size", "입자 크기", FieldType.Integer, 1, 20, 1),
                    new("ThreeDGlow", "글로우", FieldType.Number, 0, 1, 0.05),
                    new("ThreeDConnect", "연결선", FieldType.Boolean),
                    new("ThreeDDepthFog", "깊이 안개", FieldType.Number, 0, 1, 0.05),
                    new("PrimaryColor", "주 색상", FieldType.Color),
                    new("SecondaryColor", "보조 색상", FieldType.Color),
                    new("Trail", "잔상", FieldType.Number, 0, 1, 0.02)
                ]);
                break;
            case Templates.Planet:
                fields.InsertRange(0,
                [
                    new("Count", "별 개수", FieldType.Integer, 40, 500, 20),
                    new("Speed", "흐름 속도", FieldType.Number, 0.1, 4, 0.1),
                    new("Size", "별 크기", FieldType.Integer, 1, 12, 1),
                    new("PlanetSize", "행성 크기", FieldType.Integer, 12, 45, 1),
                    new("PlanetRings", "고리 표시", FieldType.Boolean),
                    new("PlanetRingCount", "고리 수", FieldType.Integer, 1, 6, 1),
                    new("PlanetRingTilt", "고리 기울기", FieldType.Number, 0.1, 0.9, 0.05),
                    new("PlanetMoons", "위성 수", FieldType.Integer, 0, 4, 1),
                    new("PlanetGlow", "대기 글로우", FieldType.Number, 0, 1, 0.05),
                    new("PlanetClouds", "성운 밀도", FieldType.Number, 0, 1, 0.05),
                    new("PlanetBands", "표면 띠", FieldType.Boolean),
                    new("PlanetRotation", "자전 속도", FieldType.Number, 0, 2, 0.05),
                    new("Palette", "성운 팔레트", FieldType.Text, Hint: "#RRGGBB를 쉼표로 구분"),
                    new("PrimaryColor", "행성 색상", FieldType.Color),
                    new("SecondaryColor", "고리·대기 색상", FieldType.Color),
                    new("Trail", "잔상", FieldType.Number, 0, 1, 0.02)
                ]);
                break;
        }

        // 템플릿별 옵션을 모두 붙인 뒤 워터마크를 맨 끝에 추가한다.
        fields.AddRange(Watermark);
        return fields;
    }
}
