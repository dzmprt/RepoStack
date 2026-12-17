using Books.Application.Exceptions;
using Books.Domain;
using MitMediator;
using RepoStack;

namespace Books.Application.UseCase.Genres.Commands.CreateGenre;

/// <summary>
/// Handler for <see cref="CreateGenreCommand"/>.
/// </summary>
/// <remarks>
/// Initializes a new instance of <see cref="CreateGenreCommandHandler"/>.
/// </remarks>
/// <param name="genreRepository">
/// Genre repository.
/// </param>
internal sealed class CreateGenreCommandHandler(IRepository<Genre> genreRepository) : IRequestHandler<CreateGenreCommand, Genre>
{
    private readonly IRepository<Genre> _genreRepository = genreRepository;

    /// <summary>
    /// Creates and saves the genre.
    /// </summary>
    /// <inheritdoc/>
    public async ValueTask<Genre> HandleAsync(CreateGenreCommand command, CancellationToken cancellationToken)
    {
        var genre = new Genre(command.GenreName);
        var inserted = await _genreRepository.AddAsync(genre,
            genres => genres.All(g => g.GenreName != genre.GenreName), cancellationToken);
        if (!inserted)
        {
            throw new BadOperationException($"Genre '{command.GenreName}' already exists.");
        }
        return genre;
    }
}
