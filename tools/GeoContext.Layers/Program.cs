using System.Globalization;
using MaxRev.Gdal.Core;
using NetTopologySuite.IO;
using OSGeo.GDAL;
using OSGeo.OGR;

try
{
    if (args is not (["raster", _] or ["list", _] or ["export", _, _, _] or ["relate", _, _, _, _]))
    {
        Console.Error.WriteLine("raster FILE | list FILE | export FILE LAYER OUTPUT.geojson | relate FILE LAYER FID_A FID_B");
        return 2;
    }
    GdalBase.ConfigureAll();
    var path = Path.GetFullPath(args[1]);
    if (!File.Exists(path)) throw new IOException("Файл слоя не найден.");
    if (args[0] == "raster")
    {
        using var raster = Gdal.OpenEx(path, 2, ["GTiff", "netCDF"], null, null)
            ?? throw new InvalidDataException("Не удалось открыть растр.");
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
        {
            width = raster.RasterXSize, height = raster.RasterYSize, bands = raster.RasterCount,
            projection = raster.GetProjectionRef(), subdatasets = raster.GetMetadata("SUBDATASETS")
        }));
        return 0;
    }
    using var data = Gdal.OpenEx(path, 4, ["GPKG", "GeoJSON", "ESRI Shapefile", "FlatGeobuf"], null, null)
        ?? throw new InvalidDataException("Не удалось открыть векторный набор.");
    if (args[0] == "list")
    {
        for (var i = 0; i < data.GetLayerCount(); i++)
        {
            using var item = data.GetLayer(i);
            Console.WriteLine(item.GetName());
        }
        return 0;
    }
    using var layer = data.GetLayerByName(args[2]) ?? throw new InvalidDataException("Слой не найден.");
    using var crs = layer.GetSpatialRef() ?? throw new InvalidDataException("Система координат слоя неизвестна.");
    if (args[0] == "relate")
    {
        var a = ReadGeometry(layer, args[3]);
        var b = ReadGeometry(layer, args[4]);
        Console.WriteLine(a.Relate(b));
        return 0;
    }
    var output = Path.GetFullPath(args[3]);
    if (!output.EndsWith(".geojson", StringComparison.OrdinalIgnoreCase))
        throw new ArgumentException("Укажите выходной файл .geojson.");
    var temporary = Path.Combine(Path.GetDirectoryName(output)!, Guid.NewGuid() + ".geojson");
    try
    {
        if (layer.GetName().StartsWith('-')) throw new InvalidDataException("Недопустимое имя слоя.");
        using var options = new GDALVectorTranslateOptions(["-f", "GeoJSON", "-t_srs", "EPSG:4326",
            "-lco", "RFC7946=YES", layer.GetName()]);
        using (var result = Gdal.wrapper_GDALVectorTranslateDestName(temporary, data, options, null, null)
            ?? throw new InvalidDataException("Не удалось преобразовать слой."))
        {
            if (result.FlushCache() != CPLErr.CE_None) throw new IOException("Ошибка записи GeoJSON.");
        }
        File.Move(temporary, output);
    }
    finally { File.Delete(temporary); }
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static NetTopologySuite.Geometries.Geometry ReadGeometry(Layer layer, string id)
{
    using var feature = layer.GetFeature(long.Parse(id, CultureInfo.InvariantCulture))
        ?? throw new InvalidDataException("Объект не найден.");
    using var geometry = feature.GetGeometryRef() ?? throw new InvalidDataException("Геометрия отсутствует.");
    var bytes = new byte[geometry.WkbSize()];
    if (geometry.ExportToWkb(bytes) != 0) throw new InvalidDataException("Ошибка чтения геометрии.");
    var result = new WKBReader().Read(bytes);
    if (!result.IsValid) throw new InvalidDataException("Геометрия невалидна.");
    return result;
}
