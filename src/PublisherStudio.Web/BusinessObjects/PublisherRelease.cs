namespace PublisherStudio.BusinessObjects;

/// <summary>Display title for the running application. Its protocol and update versions remain numeric.</summary>
/// <param name="Title">Product, version and release codename from the web assembly.</param>
public sealed record PublisherRelease(string Title);
