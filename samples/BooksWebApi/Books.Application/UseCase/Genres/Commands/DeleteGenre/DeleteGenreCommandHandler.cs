using RepoStack;
using Books.Application.Exceptions;
using Books.Domain;
using MitMediator;

namespace Books.Application.UseCase.Genres.Commands.DeleteGenre;

/// <summary>
/// Handler for <see cref="DeleteGenreCommand"/>.
/// </summary>
internal sealed class DeleteGenreCommandHandler : IRequestHandler<DeleteGenreCommand>
{
    private readonly IRepository<Genre> _genreRepository;
    
    /// <summary>
    /// Initializes a new instance of <see cref="DeleteGenreCommandHandler"/>.
    /// </summary>
    /// <param name="genreRepository">
    /// Genre repository.
    /// </param>
    public DeleteGenreCommandHandler(IRepository<Genre> genreRepository)
    {
        _genreRepository = genreRepository;
    }
    
    /// <summary>
    /// Finds and deletes the genre.
    /// </summary>
    /// <inheritdoc/>
    public async ValueTask<Unit> HandleAsync(DeleteGenreCommand command, CancellationToken cancellationToken)
    {
        var genreName = Genre.NormalizeName(command.GenreName);
        var genre = await _genreRepository.FirstOrDefaultAsync(q => q.GenreName == genreName, cancellationToken);
        if (genre is null)
        {
            throw new NotFoundException();
        }
        genre.MarkDeleted();
        await _genreRepository.DeleteAsync(g => g.GenreName == genre.GenreName, cancellationToken);
        return Unit.Value;
    }
}