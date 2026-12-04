namespace Parley.Core;

public enum VoiceGender { Male, Female }

/// Голос озвучки: Piper через sherpa-onnx, модель на язык (~67 МБ), скачивается при первом использовании.
public sealed record VoiceModel(string Id, TranslationLanguage Language, VoiceGender Gender, string Title);

/// Голоса Piper для языков озвучки. Японского в Piper нет.
public static class VoiceCatalog
{
    public static readonly IReadOnlyList<VoiceModel> All =
    [
        new("en_US-ryan-medium", TranslationLanguage.English, VoiceGender.Male, "Ryan, американский"),
        new("en_US-amy-medium", TranslationLanguage.English, VoiceGender.Female, "Amy, американский"),
        new("en_GB-alan-medium", TranslationLanguage.English, VoiceGender.Male, "Alan, британский"),
        new("de_DE-thorsten-medium", TranslationLanguage.German, VoiceGender.Male, "Thorsten"),
        new("fr_FR-tom-medium", TranslationLanguage.French, VoiceGender.Male, "Tom"),
        new("fr_FR-siwis-medium", TranslationLanguage.French, VoiceGender.Female, "Siwis"),
        new("es_ES-davefx-medium", TranslationLanguage.Spanish, VoiceGender.Male, "Davefx"),
        new("it_IT-riccardo-x_low", TranslationLanguage.Italian, VoiceGender.Male, "Riccardo"),
        new("it_IT-paola-medium", TranslationLanguage.Italian, VoiceGender.Female, "Paola"),
        new("uk_UA-ukrainian_tts-medium", TranslationLanguage.Ukrainian, VoiceGender.Male, "Ukrainian TTS"),
        new("ru_RU-denis-medium", TranslationLanguage.Russian, VoiceGender.Male, "Денис"),
        new("ru_RU-irina-medium", TranslationLanguage.Russian, VoiceGender.Female, "Ирина"),
        new("zh_CN-huayan-medium", TranslationLanguage.Chinese, VoiceGender.Female, "Huayan"),
    ];

    /// Голос нужного пола для языка; если такого пола нет — любой голос языка; null — язык не озвучить.
    public static VoiceModel? Pick(TranslationLanguage language, VoiceGender gender) =>
        All.FirstOrDefault(v => v.Language == language && v.Gender == gender) ?? All.FirstOrDefault(v => v.Language == language);
}
