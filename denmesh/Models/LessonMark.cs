using System.Globalization;
using System.Text.Json.Serialization;

namespace denmesh.Models
{
    /// <summary>
    /// Оценка (или иная отметка) за урок.
    /// </summary>
    public sealed class LessonMark
    {
        private static readonly CultureInfo RussianCulture = CultureInfo.GetCultureInfo("ru-RU");

        [JsonPropertyName("value")]
        public string? Value { get; set; }

        [JsonPropertyName("comment")]
        public string? Comment { get; set; }

        [JsonPropertyName("weight")]
        public double? Weight { get; set; }

        /// <summary>
        /// За что поставлена оценка: «Опрос», «Практическая работа»,
        /// «Цифровое домашнее задание» и т. п.
        /// </summary>
        [JsonPropertyName("control_form")]
        public string? ControlFormName { get; set; }

        [JsonIgnore]
        public string DisplayValue => string.IsNullOrWhiteSpace(Value) ? "—" : Value.Trim();

        /// <summary>Основная подпись: форма контроля, иначе комментарий.</summary>
        [JsonIgnore]
        public string PrimaryDescription =>
            !string.IsNullOrWhiteSpace(ControlFormName)
                ? ControlFormName.Trim()
                : Comment?.Trim() ?? string.Empty;

        [JsonIgnore]
        public bool HasPrimaryDescription => !string.IsNullOrEmpty(PrimaryDescription);

        /// <summary>Комментарий учителя, если форма контроля уже показана отдельно.</summary>
        [JsonIgnore]
        public string SecondaryDescription =>
            !string.IsNullOrWhiteSpace(ControlFormName) && !string.IsNullOrWhiteSpace(Comment)
                ? Comment.Trim()
                : string.Empty;

        [JsonIgnore]
        public bool HasSecondaryDescription => !string.IsNullOrEmpty(SecondaryDescription);

        /// <summary>Вес показываем только у значимых оценок — от 2 и выше.</summary>
        [JsonIgnore]
        public bool HasSignificantWeight => Weight is >= 2;

        [JsonIgnore]
        public string WeightValueText =>
            Weight is { } weight && weight >= 2
                ? weight.ToString("0.#", RussianCulture)
                : string.Empty;

        /// <summary>Подпись веса для карточки оценки, например «вес 2».</summary>
        [JsonIgnore]
        public string WeightText =>
            HasSignificantWeight ? $"вес {WeightValueText}" : string.Empty;
    }
}
