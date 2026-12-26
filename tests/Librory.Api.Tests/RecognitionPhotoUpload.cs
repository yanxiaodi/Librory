using System.Net.Http.Headers;
using System.Net.Http.Json;
using Librory.Api.Contracts;

namespace Librory.Api.Tests;

internal static class RecognitionPhotoUpload
{
    /// <summary>Uploads a small photo as the signed-in member and returns the id of the recognition job.</summary>
    public static async Task<Guid> UploadRecognitionPhotoAsync(this HttpClient client)
    {
        using var content = new MultipartFormDataContent();
        var image = new ByteArrayContent([0xFF, 0xD8, 0xFF, 0xD9]);
        image.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        content.Add(image, "photo", "shelf.jpg");

        var response = await client.PostAsync("/api/book-recognition-jobs", content);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BookRecognitionJobResponse>())!.JobId;
    }
}
