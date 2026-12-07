using AutoFixture;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using Moq.Protected;
using NUnit.Framework;
using SFA.DAS.Api.Common.Interfaces;
using SFA.DAS.EmploymentCheck.Application.Services.Learner;
using SFA.DAS.EmploymentCheck.Application.Services.NationalInsuranceNumber;
using SFA.DAS.EmploymentCheck.Infrastructure.Configuration;
using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace SFA.DAS.EmploymentCheck.Application.UnitTests.DataCollectionsApiClientTests
{
    public class WhenCallingGetWithManagedIdentity
    {
        private DataCollectionsApiClient _sut;
        private Fixture _fixture;
        private Mock<IDcTokenService> _tokenServiceMock;
        private Mock<IAzureClientCredentialHelper> _azureClientCredentialHelperMock;
        private GetNationalInsuranceNumberRequest _request;
        private Mock<HttpMessageHandler> _httpMessageHandler;
        private DataCollectionsApiConfiguration _configuration;
        private string _accessToken;
        private string _absoluteUrl;
        private const string Resource = "api://00000000-0000-0000-0000-000000000000";

        [SetUp]
        public void SetUp()
        {
            _fixture = new Fixture();

            _configuration = _fixture.Build<DataCollectionsApiConfiguration>()
                .With(c => c.BaseUrl, "https://test.local")
                .With(c => c.IdentifierUri, Resource + "/.default")
                .With(c => c.UseManagedIdentity, true)
                .Create();

            _accessToken = _fixture.Create<string>();

            _tokenServiceMock = new Mock<IDcTokenService>();

            _azureClientCredentialHelperMock = new Mock<IAzureClientCredentialHelper>();
            _azureClientCredentialHelperMock
                .Setup(x => x.GetAccessTokenAsync(Resource))
                .ReturnsAsync(_accessToken);

            _request = _fixture.Create<GetNationalInsuranceNumberRequest>();
            _absoluteUrl = _configuration.BaseUrl + _request.GetUrl;

            var response = new HttpResponseMessage
            {
                Content = new StringContent(""),
                StatusCode = HttpStatusCode.OK
            };

            _httpMessageHandler = MessageHandler.SetupMessageHandlerMock(response, _absoluteUrl);
            var httpClient = new HttpClient(_httpMessageHandler.Object);
            var clientFactory = new Mock<IHttpClientFactory>();
            clientFactory.Setup(_ => _.CreateClient(It.IsAny<string>())).Returns(httpClient);

            var hostingEnvironment = new Mock<IWebHostEnvironment>();
            hostingEnvironment.Setup(x => x.EnvironmentName).Returns("Staging");

            _sut = new DataCollectionsApiClient(
                clientFactory.Object,
                _configuration,
                hostingEnvironment.Object,
                _tokenServiceMock.Object,
                _azureClientCredentialHelperMock.Object,
                Mock.Of<ILogger<DataCollectionsApiClient>>()
                );
        }

        [Test]
        public async Task Then_The_Managed_Identity_Token_Is_Used_As_Bearer()
        {
            // Act
            await _sut.Get(_request);

            // Assert
            _httpMessageHandler.Protected()
                .Verify<Task<HttpResponseMessage>>(
                    "SendAsync", Times.Once(),
                    ItExpr.Is<HttpRequestMessage>(
                        c =>
                            c.Method.Equals(HttpMethod.Get)
                            && c.RequestUri.AbsoluteUri.Equals(_absoluteUrl)
                            && c.Headers.Authorization.Scheme.Equals("Bearer")
                            && c.Headers.Authorization.Parameter.Equals(_accessToken)
                    ),
                    ItExpr.IsAny<CancellationToken>()
                );
        }

        [Test]
        public async Task Then_The_Token_Is_Requested_For_The_Resource_Without_The_Default_Scope_Suffix()
        {
            // Act
            await _sut.Get(_request);

            // Assert
            _azureClientCredentialHelperMock.Verify(x => x.GetAccessTokenAsync(Resource), Times.Once);
        }

        [Test]
        public async Task Then_An_IdentifierUri_Without_The_Default_Scope_Suffix_Is_Used_As_Is()
        {
            // Arrange
            _configuration.IdentifierUri = Resource;

            // Act
            await _sut.Get(_request);

            // Assert
            _azureClientCredentialHelperMock.Verify(x => x.GetAccessTokenAsync(Resource), Times.Once);
        }

        [Test]
        public async Task Then_The_Client_Secret_Token_Service_Is_Not_Called()
        {
            // Act
            await _sut.Get(_request);

            // Assert
            _tokenServiceMock.Verify(x => x.GetTokenAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>()), Times.Never);
        }

        [Test]
        public async Task Then_An_Empty_Token_Throws_And_The_Endpoint_Is_Not_Called()
        {
            // Arrange
            _azureClientCredentialHelperMock
                .Setup(x => x.GetAccessTokenAsync(Resource))
                .ReturnsAsync(string.Empty);

            // Act
            Func<Task> action = async () => await _sut.Get(_request);

            // Assert
            await action.Should().ThrowAsync<HttpRequestException>();

            _httpMessageHandler.Protected()
                .Verify<Task<HttpResponseMessage>>(
                    "SendAsync", Times.Never(),
                    ItExpr.IsAny<HttpRequestMessage>(),
                    ItExpr.IsAny<CancellationToken>()
                );
        }
    }
}
