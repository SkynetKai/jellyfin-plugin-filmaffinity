namespace Jellyfin.Plugin.FilmAffinity.Models;

/// <summary>
/// Datos extraídos de la ficha de una película o serie en FilmAffinity.
/// </summary>
public sealed class FilmAffinityFilmDetails
{
    /// <summary>
    /// Identificador numérico de FilmAffinity (por ejemplo "123456").
    /// </summary>
    public string? FilmAffinityId { get; set; }

    /// <summary>
    /// Puntuación de FilmAffinity en el rango [0, 10].
    /// </summary>
    public float? Rating { get; set; }

    /// <summary>
    /// Número de votos de FilmAffinity.
    /// </summary>
    public int? VoteCount { get; set; }

    /// <summary>
    /// Título mostrado por FilmAffinity.
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// Título original, si la ficha lo incluye.
    /// </summary>
    public string? OriginalTitle { get; set; }

    /// <summary>
    /// Año de producción.
    /// </summary>
    public int? Year { get; set; }

    /// <summary>
    /// Indica si la ficha corresponde a una serie de televisión.
    /// </summary>
    public bool IsSeries { get; set; }

    /// <summary>
    /// URL de la carátula/miniatura, si se pudo extraer.
    /// </summary>
    public string? ThumbnailUrl { get; set; }

    /// <summary>
    /// Indica si hay una puntuación utilizable.
    /// </summary>
    public bool HasRating => Rating.HasValue;
}

/// <summary>
/// Resultado individual de una búsqueda en FilmAffinity.
/// </summary>
public sealed class FilmAffinitySearchResult
{
    /// <summary>
    /// Identificador numérico de FilmAffinity.
    /// </summary>
    public string FilmAffinityId { get; set; } = string.Empty;

    /// <summary>
    /// Título tal y como aparece en el listado, con año y sufijos de tipo.
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// Título limpio (sin año ni sufijos de tipo).
    /// </summary>
    public string? CleanTitle { get; set; }

    /// <summary>
    /// Título original, si el listado lo incluye.
    /// </summary>
    public string? OriginalTitle { get; set; }

    /// <summary>
    /// Año de producción.
    /// </summary>
    public int? Year { get; set; }

    /// <summary>
    /// URL de la miniatura.
    /// </summary>
    public string? ThumbnailUrl { get; set; }

    /// <summary>
    /// Indica si el resultado es una serie de televisión.
    /// </summary>
    public bool IsSeries { get; set; }

    /// <summary>
    /// Indica si el resultado es un cortometraje, vídeo, videojuego u otro formato no cinematográfico.
    /// </summary>
    public bool IsShortOrNonFeature { get; set; }

    /// <summary>
    /// Puntuación de FilmAffinity en el rango [0, 10], si la tarjeta la incluye.
    /// </summary>
    public float? Rating { get; set; }

    /// <summary>
    /// Número de votos de FilmAffinity, si la tarjeta lo incluye.
    /// </summary>
    public int? VoteCount { get; set; }

    /// <summary>
    /// Proyecta la tarjeta de búsqueda como ficha, para poder usar su nota, sus votos y su ID
    /// sin pedir la ficha completa a FilmAffinity (una petición HTTP menos por elemento).
    /// </summary>
    /// <returns>Ficha equivalente a los datos de la tarjeta.</returns>
    public FilmAffinityFilmDetails ToDetails()
        => new()
        {
            FilmAffinityId = FilmAffinityId,
            Rating = Rating,
            VoteCount = VoteCount,
            Title = CleanTitle ?? Title,
            OriginalTitle = OriginalTitle,
            Year = Year,
            IsSeries = IsSeries,
            ThumbnailUrl = ThumbnailUrl
        };
}
