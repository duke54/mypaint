using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Pinta.Core;

/// <summary>
/// Stores the reports in a repository on GitHub, which should be private.
/// See https://docs.github.com/en/rest/repos/contents
/// </summary>
public sealed class ReportUploader
{
	private readonly HttpClient client;
	private readonly string repository;
	private readonly string access_key;

	/// <param name="repository">The owner and the name, separated by a slash</param>
	/// <param name="accessKey">A personal access token that can write the contents of the repository</param>
	public ReportUploader (HttpClient client, string repository, string accessKey)
	{
		this.client = client;
		this.repository = repository;
		access_key = accessKey;
	}

	/// <returns>Whether the text could be the name of a repository</returns>
	public static bool IsRepositoryName (string text)
		=> text.Split ('/') is [{ Length: > 0 } owner, { Length: > 0 } name]
			&& (owner + name).All (c => char.IsAsciiLetterOrDigit (c) || c is '-' or '_' or '.');

	/// <summary>
	/// Adds or replaces files. Files that have the same content already are left out.
	/// </summary>
	/// <returns>The number of files that were sent</returns>
	/// <exception cref="ReportUploadException">The files can't be sent, with an explanation for the user.</exception>
	public async Task<int> SendAsync (IEnumerable<ReportFile> files, string message)
	{
		int count = 0;

		try {
			foreach (ReportFile file in files) {

				string url = $"https://api.github.com/repos/{repository}/contents/{string.Join ('/', file.Path.Split ('/').Select (Uri.EscapeDataString))}";
				string? previous = await GetHashAsync (url);

				if (previous == GetHash (file.Content))
					continue;

				Dictionary<string, string> content = new () {
					["message"] = message,
					["content"] = Convert.ToBase64String (file.Content),
				};

				if (previous is not null)
					content["sha"] = previous;

				using HttpRequestMessage request = CreateRequest (HttpMethod.Put, url);

				// Unlike with JsonContent, the length is known before the content is sent. Not all servers and proxies accept a request without it.
				request.Content = new ByteArrayContent (JsonSerializer.SerializeToUtf8Bytes (content));
				request.Content.Headers.ContentType = new MediaTypeHeaderValue ("application/json");

				using HttpResponseMessage response = await client.SendAsync (request);
				await CheckAsync (response);
				count++;
			}
		} catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException) {
			throw new ReportUploadException (Translations.GetString ("The connection to GitHub failed. Please check the internet connection."), e);
		}

		return count;
	}

	private HttpRequestMessage CreateRequest (HttpMethod method, string url)
	{
		HttpRequestMessage result = new (method, url);
		result.Headers.Authorization = new AuthenticationHeaderValue ("Bearer", access_key);
		result.Headers.Accept.Add (new MediaTypeWithQualityHeaderValue ("application/vnd.github+json"));
		result.Headers.UserAgent.Add (new ProductInfoHeaderValue ("PetersPaint", PintaCore.ProductVersion));
		result.Headers.Add ("X-GitHub-Api-Version", "2022-11-28");
		return result;
	}

	/// <returns>The hash of a file in the repository, or null if there is no such file.</returns>
	private async Task<string?> GetHashAsync (string url)
	{
		using HttpRequestMessage request = CreateRequest (HttpMethod.Get, url);
		using HttpResponseMessage response = await client.SendAsync (request);

		// This is also the answer for an empty repository, or if the access key is not valid for it.
		// In the second case, the file can't be written, so that there is an error later.
		if (response.StatusCode == HttpStatusCode.NotFound)
			return null;

		await CheckAsync (response);

		using JsonDocument document = JsonDocument.Parse (await response.Content.ReadAsByteArrayAsync ());
		return document.RootElement.GetProperty ("sha").GetString ();
	}

	/// <summary>
	/// Calculates the same hash as Git, so that a file doesn't need to be downloaded for a comparison.
	/// </summary>
	internal static string GetHash (byte[] content)
	{
		byte[] header = Encoding.ASCII.GetBytes (string.Create (CultureInfo.InvariantCulture, $"blob {content.Length}\0"));
		return Convert.ToHexStringLower (SHA1.HashData ([.. header, .. content]));
	}

	private async Task CheckAsync (HttpResponseMessage response)
	{
		if (response.IsSuccessStatusCode)
			return;

		string text = response.StatusCode switch {
			HttpStatusCode.Unauthorized => Translations.GetString ("GitHub does not accept the access key. It may have expired."),
			HttpStatusCode.Forbidden => Translations.GetString ("The access key does not allow changes. It needs the permission \"Contents: Read and write\"."),
			HttpStatusCode.NotFound => Translations.GetString ("The repository \"{0}\" does not exist, or the access key is not valid for it.", repository),
			_ => Translations.GetString ("GitHub has reported an error ({0}).", (int) response.StatusCode),
		};

		string details = await response.Content.ReadAsStringAsync ();
		throw new ReportUploadException (text, new HttpRequestException (details));
	}
}

public sealed class ReportUploadException (string message, Exception innerException) : Exception (message, innerException);
