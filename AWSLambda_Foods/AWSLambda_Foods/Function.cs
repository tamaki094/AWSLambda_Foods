using System;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.DocumentModel;
using Amazon.Lambda.APIGatewayEvents;
using Amazon.Lambda.Core;

[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.SystemTextJson.DefaultLambdaJsonSerializer))]

namespace AWSLambda_Foods
{
    public class Function
    {
        private readonly AmazonDynamoDBClient _dynamoDb = new();
        private const string TableName = "Foods";

        public async Task<APIGatewayProxyResponse> FunctionHandler(APIGatewayProxyRequest request, ILambdaContext context)
        {
            context.Logger.LogLine("Lambda de Comidas recibida. Procesando...");

            if (request == null || string.IsNullOrEmpty(request.Body))
            {
                return new APIGatewayProxyResponse
                {
                    StatusCode = (int)HttpStatusCode.BadRequest,
                    Body = "El cuerpo de la solicitud es requerido."
                };
            }

            try
            {
                var foodRequest = JsonSerializer.Deserialize<FoodRequest>(request.Body, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (foodRequest == null || string.IsNullOrEmpty(foodRequest.Name))
                {
                    return new APIGatewayProxyResponse
                    {
                        StatusCode = (int)HttpStatusCode.BadRequest,
                        Body = "El nombre de la comida ('Name') es requerido."
                    };
                }

                // 1. Obtener la tabla
                var table = Table.LoadTable(_dynamoDb, TableName);

                // 2. Simular ID Autoincremental (Contar elementos + 1)
                var scanConfig = new ScanOperationConfig();
                var search = table.Scan(scanConfig);
                var docList = await search.GetRemainingAsync();

                int nextId = docList.Count + 1;
                string finalFoodId = nextId.ToString();

                // 3. Crear el nuevo documento
                var item = new Document
                {
                    ["FoodId"] = finalFoodId,
                    ["Name"] = foodRequest.Name,
                    ["Category"] = foodRequest.Category ?? "General",
                    ["Price"] = foodRequest.Price.ToString(),
                    ["CreatedAt"] = DateTime.UtcNow.ToString("o")
                };

                // 4. Guardar en DynamoDB
                await table.PutItemAsync(item);

                var responseBody = JsonSerializer.Serialize(new
                {
                    message = "Comida registrada con éxito",
                    foodId = finalFoodId,
                    name = foodRequest.Name
                });

                return new APIGatewayProxyResponse
                {
                    StatusCode = (int)HttpStatusCode.OK,
                    Body = responseBody,
                    Headers = new System.Collections.Generic.Dictionary<string, string>
                    {
                        ["Content-Type"] = "application/json"
                    }
                };
            }
            catch (Exception ex)
            {
                context.Logger.LogError(ex, "Error en Lambda de Comidas");
                return new APIGatewayProxyResponse
                {
                    StatusCode = (int)HttpStatusCode.InternalServerError,
                    Body = JsonSerializer.Serialize(new { error = ex.Message })
                };
            }
        }
    }

    public class FoodRequest
    {
        public string Name { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public double Price { get; set; }
    }
}