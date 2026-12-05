// PdfPig akış çözme adımlarını sınırlar; sınırlanamayan süzgeci ve izin verilen boyutu aşan çıktıyı çözdürmez.
using System.IO.Compression;
using UglyToad.PdfPig.Filters;
using UglyToad.PdfPig.Tokens;

namespace SDS.Infrastructure.Importing;

internal sealed class BoundedPdfFilterProvider : IFilterProvider
{
    private const string UnboundedMessage = "PDF dosyasında güvenlik denetimi yapılamayan bir sıkıştırma yöntemi var; dosya ayrıştırılamadı.";
    private const int MaximumColumns = 100_000;
    private const int MaximumColors = 32;
    private const int MaximumBitsPerComponent = 16;
    private long total;

    public string? Problem { get; private set; }

    public IReadOnlyList<IFilter> GetFilters(DictionaryToken dictionary) => Wrap(DefaultFilterProvider.Instance.GetFilters(dictionary));

    public IReadOnlyList<IFilter> GetNamedFilters(IReadOnlyList<NameToken> names) => Wrap(DefaultFilterProvider.Instance.GetNamedFilters(names));

    public IReadOnlyList<IFilter> GetAllFilters() => Wrap(DefaultFilterProvider.Instance.GetAllFilters());

    private IReadOnlyList<IFilter> Wrap(IReadOnlyList<IFilter> filters) => filters.Select(item => (IFilter)new BoundedFilter(item, this)).ToList();

    private Memory<byte> Decode(IFilter filter, Memory<byte> input, DictionaryToken dictionary, IFilterProvider provider, int index)
    {
        if (Problem is not null) throw Reject(Problem);
        if (!filter.IsSupported) return filter.Decode(input, dictionary, provider, index);
        var kind = filter.GetType().Name;
        if (kind is not ("FlateFilter" or "AsciiHexDecodeFilter" or "Ascii85Filter" or "RunLengthFilter")) throw Reject(UnboundedMessage);
        EnsureParametersAreBounded(dictionary);
        var remaining = QuestionPaperFileInspector.MaximumPdfExpandedSize - total;
        if (kind == "FlateFilter" && MeasureFlate(input, remaining) > remaining) throw Reject(QuestionPaperFileInspector.TooLargeContentMessage);
        if (kind == "RunLengthFilter" && MeasureRunLength(input.Span) > remaining) throw Reject(QuestionPaperFileInspector.TooLargeContentMessage);
        var output = filter.Decode(input, dictionary, provider, index);
        total += output.Length;
        if (total > QuestionPaperFileInspector.MaximumPdfExpandedSize) throw Reject(QuestionPaperFileInspector.TooLargeContentMessage);
        return output;
    }

    private InvalidDataException Reject(string message)
    {
        Problem ??= message;
        return new InvalidDataException(message);
    }

    private void EnsureParametersAreBounded(DictionaryToken dictionary)
    {
        foreach (var entry in dictionary.Data)
        {
            if (entry.Key is "DecodeParms" or "DP") EnsureParameterIsBounded(entry.Value);
        }
    }

    private void EnsureParameterIsBounded(IToken token)
    {
        if (token is NullToken) return;
        if (token is ArrayToken array)
        {
            foreach (var item in array.Data) EnsureParameterIsBounded(item);
            return;
        }

        if (token is not DictionaryToken parameters) throw Reject(UnboundedMessage);
        foreach (var (name, maximum) in new[] { ("Columns", MaximumColumns), ("Colors", MaximumColors), ("BitsPerComponent", MaximumBitsPerComponent) })
        {
            if (parameters.Data.TryGetValue(name, out var value) && (value is not NumericToken number || number.Double < 0 || number.Double > maximum))
            {
                throw Reject(UnboundedMessage);
            }
        }
    }

    private static long MeasureFlate(Memory<byte> input, long limit)
    {
        var data = input.ToArray();
        var raw = data.Length > 2 ? Measure(new DeflateStream(new MemoryStream(data, 2, data.Length - 2), CompressionMode.Decompress), limit) : 0;
        var wrapped = Measure(new ZLibStream(new MemoryStream(data), CompressionMode.Decompress), limit);
        return Math.Max(raw, wrapped);
    }

    private static long Measure(Stream source, long limit)
    {
        long length = 0;
        var buffer = new byte[81920];
        using (source)
        {
            try
            {
                int read;
                while (length <= limit && (read = source.Read(buffer, 0, buffer.Length)) > 0) length += read;
            }
            catch (InvalidDataException)
            {
                return length;
            }
        }

        return length;
    }

    private static long MeasureRunLength(ReadOnlySpan<byte> input)
    {
        long length = 0;
        var position = 0;
        while (position < input.Length && input[position] != 128)
        {
            var run = input[position];
            length += run < 128 ? run + 1 : 257 - run;
            position += run < 128 ? run + 2 : 2;
        }

        return length;
    }

    private sealed class BoundedFilter(IFilter inner, BoundedPdfFilterProvider owner) : IFilter
    {
        public bool IsSupported => inner.IsSupported;

        public Memory<byte> Decode(Memory<byte> input, DictionaryToken storedDictionary, IFilterProvider filterProvider, int filterIndex)
        {
            return owner.Decode(inner, input, storedDictionary, filterProvider, filterIndex);
        }
    }
}
