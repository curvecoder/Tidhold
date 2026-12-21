namespace Tidhold.Server.Localization;

/// <summary>Registers the translation of the texts the server writes (ADR 0031).</summary>
internal static class LocalizationRegistration
{
    public static IServiceCollection AddTidholdServerTexts(this IServiceCollection services)
    {
        services.AddSingleton(_ => ServerTexts.Load(Path.Combine(AppContext.BaseDirectory, ServerTexts.FolderName)));
        services.AddProblemDetails(options => options.CustomizeProblemDetails = Translate);
        return services;
    }

    /// <summary>Puts the title, the detail and the validation messages of an error in the language the request asks for.</summary>
    private static void Translate(ProblemDetailsContext context)
    {
        var texts = context.HttpContext.RequestServices.GetRequiredService<ServerTexts>();
        var language = texts.LanguageOf(context.HttpContext.Request);
        var problem = context.ProblemDetails;
        if (problem.Title is { } title)
        {
            problem.Title = texts.Translate(title, language);
        }

        if (problem.Detail is { } detail)
        {
            problem.Detail = texts.Translate(detail, language);
        }

        if (problem is HttpValidationProblemDetails validation)
        {
            foreach (var field in validation.Errors.Keys.ToList())
            {
                validation.Errors[field] = [.. validation.Errors[field].Select(message => texts.Translate(message, language))];
            }
        }
    }
}
