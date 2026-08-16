namespace StrategicBaboon.Extensions
{
    public static class AuthSchemes
    {
        /// <summary>
        /// Validates an access token in full except for its lifetime. Used only by the refresh
        /// endpoint, which by definition is called once the access token has already expired.
        /// </summary>
        public const string ExpiredToken = "ExpiredToken";
    }
}
