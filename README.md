


# Manual Completo: LocalStack, S3, DynamoDB, Lambda y API Gateway

## Resumen rápido

01. **Levantar LocalStack**
- Inicia LocalStack para simular servicios AWS en tu máquina.

```powershell
# Opción 1: todo en una sola línea
docker run --rm -it -p 4566:4566 -p 4510-4559:4510-4559 -v /var/run/docker.sock:/var/run/docker.sock localstack/localstack
```

> En PowerShell no puedes usar `\` para continuar una línea. Si necesitas dividir el comando, usa el acento grave `` ` `` (backtick) al final de cada línea.

- Asegúrate de tener Docker corriendo.
- LocalStack expone servicios en `http://localhost:4566`.

02. **Crear tabla DynamoDB**
- Define la tabla `Foods` para almacenar tus datos.

```powershell
aws --endpoint-url=http://localhost:4566 dynamodb create-table --table-name Foods --attribute-definitions AttributeName=FoodId,AttributeType=S --key-schema AttributeName=FoodId,KeyType=HASH --provisioned-throughput ReadCapacityUnits=5,WriteCapacityUnits=5
```

- Nombre: `Foods`
- Clave primaria: `FoodId` (S)
- Throughput: ``

03. **Empaquetar Lambda en .NET**
- Compila y empaqueta tu proyecto Lambda en un ZIP.


### Codigo Proyecto
```csharp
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
```

```powershell
dotnet lambda package --output-package AWSLambda_Foods.zip
```

- Instala paquetes: `Amazon.Lambda.Core`, `Amazon.Lambda.APIGatewayEvents`, `AWSSDK.DynamoDBv2`
- Ejecuta desde la carpeta del `.csproj`.

04. **Crear función Lambda**
- Sube el ZIP a LocalStack como una función Lambda.

```powershell
aws --endpoint-url=http://localhost:4566 lambda create-function --function-name AWSLambda_Foods --runtime dotnet8 --role arn:aws:iam::000000000000:role/lambda-role --handler AWSLambda_Foods::AWSLambda_Foods.Function::FunctionHandler --zip-file fileb://AWSLambda_Foods.zip
```

- Nombre: `AWSLambda_Foods`
- Runtime: `dotnet8`
- Handler: `AWSLambda_Foods::AWSLambda_Foods.Function::FunctionHandler`

05. **Configurar API Gateway**
- Crea el API REST y el recurso `/foods`.

```powershell
aws --endpoint-url=http://localhost:4566 apigateway create-rest-api --name UsersAPI
```
```powershell
aws --endpoint-url=http://localhost:4566 apigateway create-resource --rest-api-id xcxkpfyrww --parent-id ibx1gwupu2 --path-part foods
```
```powershell
aws --endpoint-url=http://localhost:4566 apigateway put-method --rest-api-id xcxkpfyrww --resource-id msgqyvmnvq --http-method POST --authorization-type NONE
```

- Obtén `REST_API_ID`
- Crea recurso `/foods`
- Agrega método `POST`

06. **Integrar Lambda con API Gateway**
- Conecta el método `POST` al ARN de tu Lambda.

```powershell
aws --endpoint-url=http://localhost:4566 apigateway put-integration --rest-api-id xcxkpfyrww --resource-id msgqyvmnvq --http-method POST --type AWS_PROXY --integration-http-method POST --uri arn:aws:apigateway:us-east-1:lambda:path/2015-03-31/functions/arn:aws:lambda:us-east-1:000000000000:function:AWSLambda_Foods/invocations
```

- Usa el ARN de `AWSLambda_Foods`
- Tipo: `AWS_PROXY`
- Método: `POST`

07. **Dar permisos a Lambda**
- Permite que API Gateway invoque tu Lambda.

```powershell
aws --endpoint-url=http://localhost:4566 lambda add-permission --function-name AWSLambda_Foods --statement-id apigateway-foods-access --action lambda:InvokeFunction --principal apigateway.amazonaws.com
```

- Usa un `statement-id` único (ej. `apigateway-access`)
- Principal: `apigateway.amazonaws.com`

08. **Desplegar API**
- Haz disponible tu API en un stage.

```powershell
aws --endpoint-url=http://localhost:4566 apigateway create-deployment --rest-api-id xcxkpfyrww --stage-name dev

```

- Endpoint final: `http://localhost:4566/...`

---

Este manual muestra cómo levantar un entorno local completo con LocalStack para trabajar con S3, DynamoDB, Lambda y API Gateway.

## Requisitos previos
- Docker instalado y en funcionamiento
- AWS CLI instalado
- .NET 8 SDK o superior instalado (para trabajar con Lambda)
- Archivo `test.txt` disponible en el directorio de trabajo (opcional, para ejemplos de S3)
- Herramientas de Amazon Lambda: `dotnet tool install -g Amazon.Lambda.Tools`

---


# Manual Completo: LocalStack, DynamoDB, Lambda y API Gateway (Users)

## Resumen explicado

Este manual te guía paso a paso para levantar un entorno local con LocalStack y crear una API REST que expone una Lambda conectada a DynamoDB.  
⚠️ **Importante**: cada vez que el comando te devuelva un `id`, `resourceId` o `ARN`, guárdalo y reemplázalo en los siguientes pasos.

---

### 01. Levantar LocalStack
Inicia LocalStack para simular servicios AWS en tu máquina:

```powershell
docker run --rm -it -p 4566:4566 -p 4510-4559:4510-4559 -v /var/run/docker.sock:/var/run/docker.sock localstack/localstack


02. Crear tabla DynamoDB
Crea la tabla Users:

aws --endpoint-url=http://localhost:4566 dynamodb create-table `
  --table-name Users `
  --attribute-definitions AttributeName=UserId,AttributeType=S `
  --key-schema AttributeName=UserId,KeyType=HASH `
  --provisioned-throughput ReadCapacityUnits=5,WriteCapacityUnits=5


03. Empaquetar Lambda en .NET
Desde la carpeta del .csproj:

dotnet lambda package --output-package AWSLambda_Users.zip


Paquetes necesarios:

Amazon.Lambda.Core

Amazon.Lambda.APIGatewayEvents

AWSSDK.DynamoDBv2


04. Crear función Lambda
Sube el ZIP como función Lambda:


aws --endpoint-url=http://localhost:4566 lambda create-function `
  --function-name AWSLambda_Users `
  --runtime dotnet8 `
  --role arn:aws:iam::000000000000:role/lambda-role `
  --handler AWSLambda_Users::AWSLambda_Users.Function::FunctionHandler `
  --zip-file fileb://AWSLambda_Users.zip


  👉 Guarda el ARN devuelto (ejemplo: arn:aws:lambda:us-east-1:000000000000:function:AWSLambda_Users).
Este ARN lo usarás en la integración con API Gateway.


05. Configurar API Gateway
Crea el API REST:


aws --endpoint-url=http://localhost:4566 apigateway create-rest-api --name UsersAPI


👉 Guarda el id devuelto (REST_API_ID).

Obtén el recurso raíz:


aws --endpoint-url=http://localhost:4566 apigateway get-resources --rest-api-id REST_API_ID


👉 Guarda el id del recurso raíz (PARENT_RESOURCE_ID).

Crea el recurso /users:

aws --endpoint-url=http://localhost:4566 apigateway create-resource `
  --rest-api-id REST_API_ID `
  --parent-id PARENT_RESOURCE_ID `
  --path-part users

👉 Guarda el id devuelto (RESOURCE_ID).

06. Crear método POST


aws --endpoint-url=http://localhost:4566 apigateway put-method `
  --rest-api-id REST_API_ID `
  --resource-id RESOURCE_ID `
  --http-method POST `
  --authorization-type NONE


  07. Integrar Lambda con API Gateway
Reemplaza LAMBDA_ARN con el ARN de tu Lambda:


aws --endpoint-url=http://localhost:4566 apigateway put-integration `
  --rest-api-id REST_API_ID `
  --resource-id RESOURCE_ID `
  --http-method POST `
  --type AWS_PROXY `
  --integration-http-method POST `
  --uri LAMBDA_ARN


  08. Dar permisos a Lambda

  aws --endpoint-url=http://localhost:4566 lambda add-permission `
  --function-name AWSLambda_Users `
  --statement-id apigateway-access `
  --action lambda:InvokeFunction `
  --principal apigateway.amazonaws.com



  09. Desplegar API

  aws --endpoint-url=http://localhost:4566 apigateway create-deployment `
  --rest-api-id REST_API_ID `
  --stage-name dev


👉 Tu endpoint final será:


http://localhost:4566/restapis/REST_API_ID/dev/_user_request_/users


Código de ejemplo para Lambda Users


using System;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.DocumentModel;
using Amazon.Lambda.APIGatewayEvents;
using Amazon.Lambda.Core;

[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.SystemTextJson.DefaultLambdaJsonSerializer))]

namespace AWSLambda_Users
{
    public class Function
    {
        private readonly AmazonDynamoDBClient _dynamoDb = new();
        private const string TableName = "Users";

        public async Task<APIGatewayProxyResponse> FunctionHandler(APIGatewayProxyRequest request, ILambdaContext context)
        {
            context.Logger.LogLine("Lambda recibida. Procesando request...");

            if (request == null || string.IsNullOrEmpty(request.Body))
            {
                return new APIGatewayProxyResponse
                {
                    StatusCode = (int)HttpStatusCode.BadRequest,
                    Body = "Request body es requerido"
                };
            }

            try
            {
                var user = JsonSerializer.Deserialize<UserRequest>(request.Body, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (user == null || string.IsNullOrEmpty(user.UserId))
                {
                    return new APIGatewayProxyResponse
                    {
                        StatusCode = (int)HttpStatusCode.BadRequest,
                        Body = "UserId es requerido"
                    };
                }

                var table = Table.LoadTable(_dynamoDb, TableName);
                var item = new Document
                {
                    ["UserId"] = user.UserId,
                    ["Name"] = user.Name ?? string.Empty,
                    ["Role"] = user.Role ?? string.Empty,
                    ["CreatedAt"] = DateTime.UtcNow.ToString("o")
                };

                await table.PutItemAsync(item);

                var responseBody = JsonSerializer.Serialize(new
                {
                    message = "Usuario creado",
                    userId = user.UserId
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
                context.Logger.LogError(ex, "Error en FunctionHandler");
                return new APIGatewayProxyResponse
                {
                    StatusCode = (int)HttpStatusCode.InternalServerError,
                    Body = JsonSerializer.Serialize(new { error = ex.Message })
                };
            }
        }
    }

    public class UserRequest
    {
        public string UserId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
    }
}


Ejemplos reales de IDs y ARN generados en tu entorno
REST_API_ID generado: xcxkpfyrww

PARENT_RESOURCE_ID generado: ibx1gwupu2

RESOURCE_ID generado: msgqyvmnvq

LAMBDA_ARN generado: arn:aws:lambda:us-east-1:000000000000:function:AWSLambda_Users

DEPLOYMENT_ID generado: xe7qjk1cr9

👉 Con estos valores, tu endpoint real es:


http://localhost:4566/restapis/xcxkpfyrww/dev/_user_request_/users
