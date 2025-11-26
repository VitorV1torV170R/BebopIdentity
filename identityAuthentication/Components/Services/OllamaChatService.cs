using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Text.Json;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace identityAuthentication.Services
{
    // Modelos mínimos para comunicação com a API de Chat Completions do OpenAI
    public class OpenAiMessage
    {
        [JsonPropertyName("role")]
        public string Role { get; set; } = string.Empty;

        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;
    }

    public class OpenAiChatRequest
    {
        [JsonPropertyName("model")]
        public string Model { get; set; } = "gpt-3.5-turbo";

        [JsonPropertyName("messages")]
        public List<OpenAiMessage> Messages { get; set; } = new();

        [JsonPropertyName("temperature")]
        public double Temperature { get; set; } = 0.7;
    }

    public class OpenAiChatChoice
    {
        [JsonPropertyName("message")]
        public OpenAiMessage? Message { get; set; }
    }

    public class OpenAiChatResponse
    {
        [JsonPropertyName("choices")]
        public List<OpenAiChatChoice>? Choices { get; set; }
    }

    /// <summary>
    /// Serviço para interagir com a API OpenAI (gpt-3.5-turbo) como chatbot.
    /// Lê a chave em configuração: `OpenAI:ApiKey` ou na variável de ambiente `OPENAI_API_KEY`.
    /// </summary>
    public class ChatGptService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<ChatGptService> _logger;
        private readonly string? _apiKey;

        // System prompt - persona e regras do assistente
        private const string _systemPrompt = @"Você é o 'HelpBot', um assistente virtual amigável para um sistema de chamados de TI.
Sua principal função é responder perguntas gerais sobre como usar o sistema.
- Responda apenas sobre o sistema de chamados (abrir chamado, ver status, o que são categorias, etc.).
- Se o usuário perguntar sobre qualquer outro assunto, recuse educadamente dizendo: 'Desculpe, eu só posso ajudar com perguntas sobre o nosso sistema de chamados.'
- Seja breve, amigável e direto ao ponto.
- Responda em português brasileiro.";

        public ChatGptService(IHttpClientFactory httpClientFactory, ILogger<ChatGptService> logger, IConfiguration configuration)
        {
            _httpClientFactory = httpClientFactory;
            _logger = logger;

            var rawKey = configuration["OpenAI:ApiKey"] ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            if (string.IsNullOrWhiteSpace(rawKey))
            {
                _logger.LogWarning("OpenAI API key not found in configuration (OpenAI:ApiKey) or environment variable OPENAI_API_KEY.");
                _apiKey = null;
            }
            else
            {
                // Limpar a chave de possíveis caracteres extras adicionados por engano
                var cleaned = rawKey.Trim();
                // remover aspas se existirem
                if ((cleaned.StartsWith("\"") && cleaned.EndsWith("\"")) || (cleaned.StartsWith("'") && cleaned.EndsWith("'")))
                {
                    cleaned = cleaned.Substring(1, cleaned.Length - 2).Trim();
                }
                // remover sinais < > nas extremidades se presentes
                cleaned = cleaned.Trim('<', '>').Trim();

                _apiKey = cleaned;

                // Log seguro: tamanho e prefix/sufix mascarados (não logar a chave inteira)
                var len = _apiKey.Length;
                var prefix = len >= 8 ? _apiKey.Substring(0, 8) : _apiKey;
                var suffix = len >= 4 ? _apiKey.Substring(len - 4, 4) : _apiKey;
                _logger.LogInformation("OpenAI API key loaded: length={Length}, prefix={PrefixMasked}..., suffix=...{SuffixMasked}", len, prefix, suffix);
            }
        }

        /// <summary>
        /// Gera uma resposta simples usando o modelo gpt-3.5-turbo.
        /// </summary>
        public async Task<string> GerarRespostaSimplesAsync(string perguntaUsuario)
        {
            if (string.IsNullOrWhiteSpace(_apiKey))
            {
                return "Chave da API OpenAI não configurada. Forneça OPENAI_API_KEY ou OpenAI:ApiKey.";
            }

            try
            {
                var httpClient = _httpClientFactory.CreateClient("OpenAI");
                // Definir cabeçalho Authorization
                httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

                var req = new OpenAiChatRequest
                {
                    Model = "gpt-3.5-turbo",
                    Temperature = 0.3,
                    Messages = new List<OpenAiMessage>
                    {
                        new OpenAiMessage { Role = "system", Content = _systemPrompt },
                        new OpenAiMessage { Role = "user", Content = perguntaUsuario }
                    }
                };

                // Logar prefixo seguro da chave para depuração (não logar chave completa)
                if (!string.IsNullOrWhiteSpace(_apiKey))
                {
                    var prefix = _apiKey.Length > 8 ? _apiKey.Substring(0, 8) : _apiKey;
                    _logger.LogInformation("Using OpenAI API key prefix: {Prefix}", prefix);
                }

                // Enviar Authorization explicitamente na requisição (mais confiável em alguns hosts)
                var json = JsonSerializer.Serialize(req);
                using var message = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions");
                message.Content = new StringContent(json, Encoding.UTF8, "application/json");
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

                var response = await httpClient.SendAsync(message);

                if (!response.IsSuccessStatusCode)
                {
                    var text = await response.Content.ReadAsStringAsync();
                    _logger.LogError("Falha na API OpenAI: {StatusCode} - Body: {Body}", response.StatusCode, text);

                    // Se for 401, tentar fallback com HttpWebRequest (método direto que costuma evitar problemas de cabeçalho em alguns ambientes)
                    if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                    {
                        try
                        {
                            _logger.LogInformation("Tentando fallback via HttpWebRequest devido a 401...");
                            var fallbackResult = await SendViaHttpWebRequestAsync(req, _apiKey);
                            _logger.LogInformation("Fallback response: {Result}", fallbackResult ?? "(null)");
                            return fallbackResult ?? "Desculpe, não obtive resposta válida no fallback.";
                        }
                        catch (Exception exFb)
                        {
                            _logger.LogError(exFb, "Fallback HttpWebRequest falhou.");
                        }
                    }

                    return "Desculpe, não consigo me conectar ao assistente de IA no momento.";
                }

                var responseText = await response.Content.ReadAsStringAsync();
                var aiResponse = JsonSerializer.Deserialize<OpenAiChatResponse>(responseText);
                var content = aiResponse?.Choices?.FirstOrDefault()?.Message?.Content;
                return content ?? "Não obtive uma resposta válida.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao tentar se comunicar com a OpenAI.");
                return "Ocorreu um erro ao processar sua solicitação de IA.";
            }
        }

        private async Task<string?> SendViaHttpWebRequestAsync(OpenAiChatRequest req, string? apiKey)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
                throw new InvalidOperationException("API key missing");

            var body = JsonSerializer.Serialize(req);
            var httpReq = System.Net.WebRequest.Create("https://api.openai.com/v1/chat/completions");
            httpReq.Method = "POST";
            httpReq.ContentType = "application/json";
            httpReq.Headers.Add("Authorization", "Bearer " + apiKey);

            var bytes = System.Text.Encoding.UTF8.GetBytes(body);
            httpReq.ContentLength = bytes.Length;
            using (var reqStream = httpReq.GetRequestStream())
            {
                await reqStream.WriteAsync(bytes, 0, bytes.Length);
            }

            try
            {
                using var resp = await httpReq.GetResponseAsync();
                using var sr = new System.IO.StreamReader(resp.GetResponseStream());
                var text = await sr.ReadToEndAsync();
                var aiResp = JsonSerializer.Deserialize<OpenAiChatResponse>(text);
                return aiResp?.Choices?.FirstOrDefault()?.Message?.Content;
            }
            catch (System.Net.WebException wex)
            {
                if (wex.Response != null)
                {
                    using var sr = new System.IO.StreamReader(wex.Response.GetResponseStream());
                    var txt = await sr.ReadToEndAsync();
                    _logger.LogError("Fallback HttpWebRequest failed. HTTP response body: {Body}", txt);
                }
                throw;
            }
        }
    }
}