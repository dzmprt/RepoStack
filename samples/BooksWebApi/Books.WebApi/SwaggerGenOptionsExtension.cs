using System.Reflection;
using Books.Domain;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Books.WebApi;

internal static class SwaggerGenOptionsExtension
{
    public static void ConfigureSwagger(this SwaggerGenOptions options)
    {
        options.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "Books.WebApi sample.",
            Version = "v1",
            Description = "Github: https://github.com/dzmprt/RepoStack",
        });

        options.OperationFilter<GetGenresResponseFilter>();

        var xmlFilename = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
        options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, xmlFilename));
    }
}

internal sealed class GetGenresResponseFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (operation.OperationId != "GetGenres" ||
            operation.Responses?["200"].Content?["application/json"] is not OpenApiMediaType json)
        {
            return;
        }

        json.Schema = new OpenApiSchema
        {
            Description = "Returns an array when genreName is omitted and a single genre when it is supplied.",
            OneOf =
            [
                context.SchemaGenerator.GenerateSchema(typeof(Genre[]), context.SchemaRepository),
                context.SchemaGenerator.GenerateSchema(typeof(Genre), context.SchemaRepository)
            ]
        };
    }
}
