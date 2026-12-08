using System.ComponentModel;

namespace Polhem.OAuth2.UnitTests
{
    public class TokenAuthorizationResultTests
    {
        [Fact]
        [DisplayName("Success creates a successful result with a read-only copy of the callback parameters")]
        public void Success_ValidArguments_CopiesCallbackParameters()
        {
            var token = new TokenResponse("access");
            var parameters = new Dictionary<string, string> { ["picked_file_ids"] = "1" };

            var result = TokenAuthorizationResult.Success("Google", token, parameters);
            parameters["picked_file_ids"] = "2";

            Assert.True(result.IsSuccess);
            Assert.Equal("Google", result.ProviderName);
            Assert.Same(token, result.Token);
            Assert.Equal("1", result.CallbackParameters["picked_file_ids"]);
            Assert.False(result.CallbackParameters is IDictionary<string, string> { IsReadOnly: false });
            Assert.Null(result.Exception);
        }

        [Fact]
        [DisplayName("Failure creates a failed result that carries only the exception")]
        public void Failure_Exception_CreatesFailedResult()
        {
            var exception = new OAuth2Exception("Failed.");

            var result = TokenAuthorizationResult.Failure(exception);

            Assert.False(result.IsSuccess);
            Assert.Same(exception, result.Exception);
            Assert.Null(result.ProviderName);
            Assert.Null(result.Token);
            Assert.Empty(result.CallbackParameters);
        }

        [Fact]
        [DisplayName("Success and Failure reject null arguments, and Success accepts null callback parameters")]
        public void Factories_NullArguments_ThrowArgumentNullException()
        {
            var token = new TokenResponse("access");

            Assert.Throws<ArgumentNullException>(() => TokenAuthorizationResult.Success(null!, token));
            Assert.Throws<ArgumentNullException>(() => TokenAuthorizationResult.Success("Google", null!));
            Assert.Throws<ArgumentNullException>(() => TokenAuthorizationResult.Failure(null!));
            Assert.Empty(TokenAuthorizationResult.Success("Google", token).CallbackParameters);
        }
    }
}
